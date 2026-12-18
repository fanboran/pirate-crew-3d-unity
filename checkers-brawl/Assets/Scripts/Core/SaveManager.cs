using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace CheckersBrawl.Core
{
    /// <summary>
    /// 存档/读档服务（含键值持久化职责）。
    ///
    /// 【架构定位】
    ///   全局服务，由 Bootstrapper 创建并随 Services 对象 DontDestroyOnLoad（同 SceneLoader）。
    ///   Core 层不依赖玩法模块：玩法数据（战役进度、设置）由玩法模块持有并传入槽位 API 落盘。
    ///
    /// 【核心职责】
    ///   1. 多槽位存档：SaveToSlot / LoadFromSlot / DeleteSlot / ListSlots / SlotExists
    ///   2. 槽位元数据：独立 _meta.json；GetSlotMeta / ListSlots 以元数据为唯一来源、不碰槽位文件
    ///      （本工程定案：以元数据为唯一来源，不扫描/读取槽位文件。唯一例外见 ListSlots 的
    ///      「有档无 meta」兜底——只扫文件名、不读内容）
    ///   3. 事件通知：本地 event + 转发 EventBus 频道（SaveEvents.SaveCompleted / LoadCompleted）
    ///   4. 结构版本门卫：读写都以档内 <see cref="SaveData.SchemaVersion"/> 为界——比当前新的档拒读、
    ///      槽位里躺着比当前新的档时不覆盖；比当前旧的档经 <see cref="MigrationSteps"/> 逐级迁移
    ///   5. 旧产品名目录迁移：默认存档根首次解析时，把旧产品名目录下的存档复制过来
    ///      （<see cref="LegacyProductNames"/>），产品改名前的进度不丢
    ///
    /// 【存档写入路径】只有两条：手动存档（SaveToSlot）与战役结算落盘（CampaignApi 战后写进度，
    ///   内部同样走 SaveToSlot）；本类不含定时快照。
    ///
    /// 【文件布局】&lt;SaveRootPath&gt;/slot_{n}.json、&lt;SaveRootPath&gt;/_meta.json（+ .bak / .tmp）
    ///   默认 SaveRootPath = Application.persistentDataPath/saves；测试或特殊平台可注入覆盖。
    ///
    /// 【键值持久化】键值随档写入（<see cref="SaveData.GetData"/> / <see cref="SaveData.SetData"/>），
    ///   不另开全局文件。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SaveManager : MonoBehaviour
    {
        [SerializeField] string savesFolder = "saves";

        string _saveRootPath;
#if UNITY_EDITOR
        // 测试启动时 Awake 会先要求目录，早于各夹具的 SetUp / Initialize。
        // 只给无界面测试进程一个独立默认值；不解析个人目录或触发旧档迁移。
        static readonly Lazy<string> TestRoot = new Lazy<string>(() =>
            Path.Combine(Path.GetTempPath(), "pc3d-batch-" + Guid.NewGuid().ToString("N"), "saves"));
        static readonly bool IsTestProcess = Array.Exists(Environment.GetCommandLineArgs(),
            arg => string.Equals(arg, "-runTests", StringComparison.OrdinalIgnoreCase));
#endif
        SaveFileIO _io;

        /// <summary>默认存档根的旧目录迁移是否已做过（每实例一次，见 <see cref="MigrateLegacySavesOnce"/>）。</summary>
        bool _legacySavesMigrated;

        /// <summary>
        /// 全局访问入口（由 Bootstrapper 创建本组件后可用）。
        /// 【定位】与 <see cref="Services"/> 注册表双轨并存：本属性是**便捷过渡入口**，
        /// 权威定位器是 <see cref="Services"/>（Bootstrapper 已把本组件 Register 进注册表）——
        /// 新代码优先经 Services 解析，本属性仅为存量调用点保留。
        /// </summary>
        public static SaveManager Instance { get; private set; }

        /// <summary>存档成功。</summary>
        public event Action<int> SaveCompleted;

        /// <summary>读档成功。</summary>
        public event Action<int> LoadCompleted;

        /// <summary>
        /// 当前存档结构版本。写槽时盖到 <see cref="SaveData.SchemaVersion"/> 上；读档以它为界：
        /// 比它新的档拒读，比它旧的档经 <see cref="MigrationSteps"/> 逐级升上来。
        /// 与游戏版本（Application.version）无关——游戏升了几版，只要存档结构没变就不必动它；
        /// 结构发生不兼容变化时才 +1，并在迁移表登记"上一级 → 这一级"的函数。
        /// </summary>
        public const int CurrentSchemaVersion = 1;

        /// <summary>
        /// 结构版本迁移表：下标 i 的函数把结构版本 i 的档升到 i + 1。
        ///
        /// 【读档时怎么走】档的结构版本低于当前时，从下标 = 档的版本起依次执行到当前版本的前一级；
        /// 每步成功后由读档管线把档的 SchemaVersion 盖成 i + 1，函数只管变换数据。函数对传入档做
        /// 升级变换并返回同一（或新）实例；返回 null 视为迁移失败，读档整体拒绝
        /// （Log.Error + 返回 null，不吐半截档）。
        ///
        /// 【每一级都必须登记】档的版本到当前版本之间若有某一级没有函数，读档同样拒绝：
        /// 少一步迁移就盖上新版本号，等于把不认识的档静默错读。结构没变、只前进版本号的一级
        /// 登记恒等函数。
        /// </summary>
        public static readonly List<Func<SaveData, SaveData>> MigrationSteps =
            new List<Func<SaveData, SaveData>>
            {
                // 0 → 1：没有结构版本号的档 → 带版本号，数据布局不变。
                data => data,
            };

        /// <summary>
        /// 用过的旧产品名，按时间先后排列（旧 → 新）。<c>Application.persistentDataPath</c> 的末级
        /// 目录是产品名，产品每改一次名存档就换一个目录，老档对玩家不可见；默认存档根首次解析时，
        /// 从这些产品名的同级目录把存档复制过来（<see cref="MigrateLegacySaveRoots"/>）。
        /// 现产品名不在此列：它就是当前存档目录。
        /// </summary>
        static readonly string[] LegacyProductNames = { "Pirate Crew 3D", "军团夺宝" };

        /// <summary>
        /// 存档根目录。默认 <c>Application.persistentDataPath/saves</c>；
        /// 设置后立即切换到新目录（测试注入临时目录的关键入口）；赋空则回退默认值。
        /// 默认根每实例首次解析时先做一次旧产品名目录迁移（<see cref="MigrateLegacySavesOnce"/>）；
        /// 注入的根不做——测试 / 特殊平台的目录背后没有"上一个产品名的目录"。
        /// </summary>
        public string SaveRootPath
        {
            get
            {
                if (!string.IsNullOrEmpty(_saveRootPath))
                    return _saveRootPath;
#if UNITY_EDITOR
                if (IsTestProcess && Application.isBatchMode) return TestRoot.Value;
#endif

                string folder = string.IsNullOrEmpty(savesFolder) ? "saves" : savesFolder;
                // 录制试玩只用本局的隔离存档，不触发正式进度迁移或写入。
                if (LocalDuel.TryGet(out string key, out _)) return Path.Combine(LocalDuel.Folder(key), "saves");
                string root = Path.Combine(Application.persistentDataPath, folder);
                MigrateLegacySavesOnce(root, folder);
                return root;
            }
            set
            {
                _saveRootPath = value;
                _io = null; // 惰性重建，指向新目录
            }
        }

        SaveFileIO Io => _io ?? (_io = new SaveFileIO(SaveRootPath));

        /// <summary>
        /// 默认存档根的旧目录迁移：每实例只做一次，先置位再干活——迁移途中抛异常也不会每次访问
        /// 存档根都重来。只在运行态做：非运行态下解析默认根的只有 EditMode 用例（SaveRootPath 的
        /// 回落断言），单元测试不该动玩家真实的存档目录。迁移失败只记错误，不挡游戏。
        /// </summary>
        void MigrateLegacySavesOnce(string currentRoot, string folder)
        {
            if (_legacySavesMigrated)
                return;
            _legacySavesMigrated = true;

            if (!Application.isPlaying)
                return;

            try
            {
                // 旧产品名目录与现产品名目录同级：都在 persistentDataPath 的上一级之下。
                // 按"新 → 旧"逐个迁，同一槽位以较新的旧目录为准。
                string parent = Path.GetDirectoryName(Application.persistentDataPath);
                var legacyRoots = new string[LegacyProductNames.Length];
                for (int i = 0; i < LegacyProductNames.Length; i++)
                {
                    legacyRoots[i] = Path.Combine(
                        parent, LegacyProductNames[LegacyProductNames.Length - 1 - i], folder);
                }

                int copied = MigrateLegacySaveRoots(currentRoot, legacyRoots);
                if (copied > 0)
                {
                    global::CheckersBrawl.Core.Log.Info("[SaveManager] 已从旧产品名的存档目录迁入 "
                        + copied + " 个存档: " + currentRoot);
                }
            }
            catch (Exception e)
            {
                global::CheckersBrawl.Core.Log.Error("[SaveManager] 迁移旧产品名目录的存档失败: " + e);
            }
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                global::CheckersBrawl.Core.Log.Warn("[SaveManager] 已存在实例，销毁重复对象: " + name);
                Destroy(gameObject);
                return;
            }

            Instance = this;

            // DontDestroyOnLoad 由 Bootstrapper 统一处理（同 SceneLoader 约定）。
            try
            {
                Io.EnsureDirectory();
            }
            catch (Exception e)
            {
                global::CheckersBrawl.Core.Log.Error("[SaveManager] 创建存档目录失败: " + e);
            }
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        // ------------------------------------------------------------------
        // 槽位 API
        // ------------------------------------------------------------------

        /// <summary>
        /// 保存数据到指定槽位（对应 <c>save_to_slot</c>）。
        /// 会覆盖 data 的 SchemaVersion / Version / Timestamp / DisplayName，并更新 _meta.json。
        /// 槽位里已有更新结构版本的存档时拒绝覆盖：保留原档、Log.Error、返回 false。
        /// </summary>
        /// <param name="slot">槽位号（非负；当前占用：1 = 战役进度、9 = 设置档，0 无占用方）。</param>
        /// <param name="data">存档数据；为 null 直接失败。</param>
        /// <param name="displayName">显示名称；空则用「槽位 n」。</param>
        public bool SaveToSlot(int slot, SaveData data, string displayName = "")
        {
            if (data == null)
            {
                global::CheckersBrawl.Core.Log.Error("[SaveManager] SaveToSlot 收到空数据，slot=" + slot);
                return false;
            }

            if (!ExistingSaveMayBeOverwritten(slot))
                return false;

            data.SchemaVersion = CurrentSchemaVersion;
            data.Version = GameVersion();
            data.Timestamp = NowUnixSeconds();
            data.DisplayName = string.IsNullOrEmpty(displayName) ? ("槽位 " + slot) : displayName;

            if (!Io.SaveSlot(slot, data))
                return false;

            UpsertMetaSlot(Io, slot, data.DisplayName, data.Timestamp);

            SaveCompleted?.Invoke(slot);
            EventBus.Publish(SaveEvents.SaveCompleted, slot);
            return true;
        }

        /// <summary>
        /// 从指定槽位读取（对应 <c>load_from_slot</c>）。
        /// 失败或不存在返回 null。
        /// </summary>
        public SaveData LoadFromSlot(int slot)
        {
            SaveData data = LoadSlotCore(slot);
            if (data == null)
                return null;

            LoadCompleted?.Invoke(slot);
            EventBus.Publish(SaveEvents.LoadCompleted, slot);
            return data;
        }

        /// <summary>
        /// 静默读档：与 <see cref="LoadFromSlot"/> 同一套读取（含 .bak 回滚），但**不广播**
        /// 本地 <see cref="LoadCompleted"/> 与 <c>SaveEvents.LoadCompleted</c>。
        /// 给"读档只是拿数据的中间步骤"的调用方用（如保存前读回旧档做合并）——那种读档
        /// 一旦广播出去，监听方会把它当成"用户执行了读档"，触发不该有的界面刷新/状态重载。
        /// </summary>
        public SaveData TryLoadSlotQuiet(int slot)
        {
            return LoadSlotCore(slot);
        }

        /// <summary>
        /// LoadFromSlot / TryLoadSlotQuiet 共用的读取体（不含任何事件通知）：
        /// 文件层读取（含 .bak 回滚）→ 结构版本校验 → <see cref="MigrationSteps"/> 逐级迁移。
        /// 结构版本比当前新、迁移缺步骤或迁移失败一律 Log.Error 留痕并返回 null——
        /// 绝不把不认识的档当旧档静默错读。
        /// </summary>
        SaveData LoadSlotCore(int slot)
        {
            SaveData data = Io.LoadSlot(slot);
            if (data == null)
            {
                global::CheckersBrawl.Core.Log.Warn("[SaveManager] 读档失败或槽位不存在: " + slot);
                return null;
            }

            if (data.SchemaVersion > CurrentSchemaVersion)
            {
                global::CheckersBrawl.Core.Log.Error(
                    "[SaveManager] 槽位 " + slot + " 的存档结构版本不受支持（档 " + data.SchemaVersion
                    + " 高于当前 " + CurrentSchemaVersion + "，来自更新版本的游戏），拒绝读取");
                return null;
            }

            // 档的结构版本低于当前：从档的版本起逐级升到当前。负数版本只可能来自损坏/手改的档，
            // 同样落进"没有这一级迁移步骤"的分支被拒。
            for (int from = data.SchemaVersion; from < CurrentSchemaVersion; from++)
            {
                if (from < 0 || from >= MigrationSteps.Count)
                {
                    global::CheckersBrawl.Core.Log.Error("[SaveManager] 槽位 " + slot + " 读档迁移缺少结构版本 "
                        + from + " → " + (from + 1) + " 的迁移步骤，拒绝读取");
                    return null;
                }

                data = MigrationSteps[from](data);
                if (data == null)
                {
                    global::CheckersBrawl.Core.Log.Error("[SaveManager] 槽位 " + slot + " 读档迁移失败（结构版本 "
                        + from + " → " + (from + 1) + " 的迁移步骤返回 null），拒绝读取");
                    return null;
                }

                data.SchemaVersion = from + 1;
            }

            return data;
        }

        /// <summary>
        /// 写槽守卫：槽位文件的存档结构版本不高于当前才允许覆盖。更新的档来自更新的游戏版本，
        /// 本版本读不了它（读档已拒），放任写入等于用旧程序把玩家更新的进度冲掉。
        /// 文件不存在 / 读不了 / 解析不动时放行——没有可读的版本信息就不算"更新的档"
        /// （损坏档的处置归读侧的 .bak 回滚）。
        /// </summary>
        bool ExistingSaveMayBeOverwritten(int slot)
        {
            SaveData existing = ReadJsonFileOnly<SaveData>(Io.GetSlotPath(slot));
            if (existing != null && existing.SchemaVersion > CurrentSchemaVersion)
            {
                global::CheckersBrawl.Core.Log.Error(
                    "[SaveManager] 槽位 " + slot + " 已有更新的存档（存档结构版本 " + existing.SchemaVersion
                    + " 高于当前 " + CurrentSchemaVersion + "），拒绝覆盖以保留原档——请改用新版游戏存档。");
                return false;
            }

            return true;
        }

        /// <summary>
        /// 只读读取一个存档 JSON（不存在 / 读不了 / 解析不动返回 null）。不走 <see cref="SaveFileIO"/>
        /// 读路径的 .bak 回滚：只关心"文件里写了什么"的地方（写槽守卫、旧目录迁移）不该因此改动文件。
        /// </summary>
        static T ReadJsonFileOnly<T>(string path) where T : class
        {
            try
            {
                return File.Exists(path) ? JsonUtility.FromJson<T>(File.ReadAllText(path)) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>读取槽位元数据（只读 _meta.json，不碰槽位文件）；不存在返回 null。</summary>
        public SlotMeta GetSlotMeta(int slot)
        {
            List<SlotMeta> slots = LoadMetaSlots();
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] != null && slots[i].Slot == slot)
                    return slots[i];
            }

            return null;
        }

        /// <summary>
        /// 列出全部槽位元数据；按槽位号升序。
        /// 以 _meta.json 为唯一来源，外加「有档无 meta」兜底（见 <see cref="AppendOrphanSlotFallbacks"/>）。
        /// </summary>
        public List<SlotMeta> ListSlots()
        {
            List<SlotMeta> slots = LoadMetaSlots();
            AppendOrphanSlotFallbacks(slots);
            slots.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            return slots;
        }

        /// <summary>
        /// 删除槽位（对应 <c>delete_slot</c>）：文件存在才删除并清元数据，
        /// 返回是否真的删掉了文件。
        /// </summary>
        public bool DeleteSlot(int slot)
        {
            bool deleted = Io.DeleteSlot(slot);
            if (deleted)
                RemoveMetaSlot(slot);

            return deleted;
        }

        /// <summary>槽位文件是否存在（对应 <c>slot_exists</c>）。</summary>
        public bool SlotExists(int slot)
        {
            return Io.SlotExists(slot);
        }

        // ------------------------------------------------------------------
        // _meta.json 读写
        // ------------------------------------------------------------------

        List<SlotMeta> LoadMetaSlots()
        {
            SaveMetaData meta = Io.LoadMeta();
            if (meta == null || meta.Slots == null)
                return new List<SlotMeta>();

            return meta.Slots.FindAll(m => m != null);
        }

        /// <summary>
        /// 「有档无 meta」兜底：槽位文件存在、_meta.json 里却没有对应行的槽位，
        /// 合成一个兜底行补进列表（显示名「槽位 N」= 写侧默认名，时间戳取文件最后写入时间）。
        ///
        /// 【兜底语义】_meta.json 是列表页唯一来源（本类定案），但它是**单点**：
        /// 一次损坏/误删就会静默隐藏全部槽位——列表页空掉比丢档更糟，玩家会误以为存档没了。
        /// 本兜底只扫目录里的文件名、不读取槽位内容，不改变元数据的读写路径；它只保证
        /// 孤儿档在列表页可见，随后由既有的读档 / 删除操作自然接管。
        /// </summary>
        void AppendOrphanSlotFallbacks(List<SlotMeta> slots)
        {
            string[] files;
            try
            {
                files = Directory.GetFiles(SaveRootPath, "slot_*.json");
            }
            catch (Exception)
            {
                return; // 目录不存在 / 不可达：按无兜底处理，读档路径自会报错
            }

            for (int i = 0; i < files.Length; i++)
            {
                int slot = ParseSlotFileName(files[i]);
                if (slot < 0 || slots.Exists(m => m.Slot == slot))
                    continue;

                long timestamp = 0;
                try
                {
                    timestamp = new DateTimeOffset(File.GetLastWriteTimeUtc(files[i])).ToUnixTimeSeconds();
                }
                catch (Exception)
                {
                    // 取不到文件时间就留 0：兜底行仍可见，只是列表排序里排最前
                }

                slots.Add(new SlotMeta
                {
                    Slot = slot,
                    DisplayName = "槽位 " + slot,
                    Timestamp = timestamp,
                });
            }
        }

        /// <summary>从文件名解析槽位号（仅接受 slot_{非负整数}.json）；其余形态返回 -1。</summary>
        static int ParseSlotFileName(string path)
        {
            string name = Path.GetFileName(path);
            const string prefix = "slot_";
            const string suffix = ".json";
            if (!name.StartsWith(prefix, StringComparison.Ordinal)
                || !name.EndsWith(suffix, StringComparison.Ordinal))
                return -1;

            string digits = name.Substring(prefix.Length, name.Length - prefix.Length - suffix.Length);
            // NumberStyles.None：纯数字，连符号都不收——负槽位号本就是非法域
            return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int slot)
                ? slot
                : -1;
        }

        /// <summary>在 io 所指目录的 _meta.json 里登记（或刷新）一个槽位的元数据。</summary>
        static void UpsertMetaSlot(SaveFileIO io, int slot, string displayName, long timestamp)
        {
            try
            {
                SaveMetaData meta = io.LoadMeta() ?? new SaveMetaData();
                if (meta.Slots == null)
                    meta.Slots = new List<SlotMeta>();

                SlotMeta existing = meta.Slots.Find(m => m != null && m.Slot == slot);
                if (existing == null)
                {
                    meta.Slots.Add(new SlotMeta
                    {
                        Slot = slot,
                        DisplayName = displayName,
                        Timestamp = timestamp
                    });
                }
                else
                {
                    existing.DisplayName = displayName;
                    existing.Timestamp = timestamp;
                }

                io.SaveMeta(meta);
            }
            catch (Exception e)
            {
                // 元数据写失败不影响存档本体，但必须按错误留痕：定案是「元数据是列表页唯一
                // 来源」——写失败意味着这档从列表页消失（玩家视角 = 存档丢了），属于用户真实
                // 受损，Warn 级别在发布版会被编译剔除，受害者看不到任何痕迹。
                global::CheckersBrawl.Core.Log.Error("[SaveManager] 更新存档元数据失败: " + e);
            }
        }

        void RemoveMetaSlot(int slot)
        {
            try
            {
                SaveMetaData meta = Io.LoadMeta();
                if (meta == null || meta.Slots == null)
                    return;

                int removed = meta.Slots.RemoveAll(m => m != null && m.Slot == slot);
                if (removed > 0)
                    Io.SaveMeta(meta);
            }
            catch (Exception e)
            {
                global::CheckersBrawl.Core.Log.Warn("[SaveManager] 删除存档元数据失败: " + e);
            }
        }

        // ------------------------------------------------------------------
        // 旧产品名存档目录迁移
        // ------------------------------------------------------------------

        /// <summary>
        /// 把旧存档目录里的档复制到当前存档目录，返回复制过来的槽位数。
        ///
        /// 【只给一档都没有的当前目录开张】当前目录里已有任何 slot_*.json 就直接返回：那说明玩家
        /// 已经在新目录下玩过，此时再搬旧档只会复活玩家亲手删掉的进度。
        ///
        /// 【只复制，不动旧目录】旧目录原样保留——复制中途失败、或玩家换回旧版本时，旧档还在。
        /// 每个槽位连 .bak 与 _meta.json 里的条目一起带过来：档、损坏回滚的备份、列表页的
        /// 显示名不分家。
        ///
        /// 【多个旧目录】<paramref name="legacyRoots"/> 按新 → 旧给出，逐个处理；同一槽位以较新的
        /// 旧目录为准（已有的档一律不覆盖），较旧的目录只补较新目录没有的槽位。
        /// </summary>
        public static int MigrateLegacySaveRoots(string currentRoot, IList<string> legacyRoots)
        {
            if (Directory.Exists(currentRoot) && Directory.GetFiles(currentRoot, "slot_*.json").Length > 0)
                return 0;

            int copied = 0;
            for (int i = 0; i < legacyRoots.Count; i++)
            {
                string legacyRoot = legacyRoots[i];
                try
                {
                    if (!Directory.Exists(legacyRoot))
                        continue;

                    string[] slotFiles = Directory.GetFiles(legacyRoot, "slot_*.json");
                    SaveMetaData legacyMeta = ReadJsonFileOnly<SaveMetaData>(
                        Path.Combine(legacyRoot, SaveFileIO.MetaFileName));
                    for (int f = 0; f < slotFiles.Length; f++)
                    {
                        if (CopyLegacySlot(currentRoot, slotFiles[f], legacyMeta))
                            copied++;
                    }
                }
                catch (Exception e)
                {
                    // 一个旧目录出问题不挡其余旧目录；旧目录原样保留。
                    global::CheckersBrawl.Core.Log.Error("[SaveManager] 迁移旧存档目录失败: " + legacyRoot + "\n" + e);
                }
            }

            return copied;
        }

        /// <summary>
        /// 把旧目录里的一个槽位复制到当前目录（slot 文件 + .bak + 元数据条目）。
        /// 当前目录已有该档时不动、返回 false；文件名不是合法槽位名的跳过。
        /// </summary>
        static bool CopyLegacySlot(string currentRoot, string slotFile, SaveMetaData legacyMeta)
        {
            int slot = ParseSlotFileName(slotFile);
            if (slot < 0)
                return false;

            string slotPath = Path.Combine(currentRoot, Path.GetFileName(slotFile));
            if (File.Exists(slotPath))
                return false;

            Directory.CreateDirectory(currentRoot);
            File.Copy(slotFile, slotPath, overwrite: false);

            string backupPath = slotPath + SaveFileIO.BackupExtension;
            string legacyBackup = slotFile + SaveFileIO.BackupExtension;
            if (File.Exists(legacyBackup) && !File.Exists(backupPath))
                File.Copy(legacyBackup, backupPath, overwrite: false);

            if (legacyMeta != null && legacyMeta.Slots != null)
            {
                SlotMeta entry = legacyMeta.Slots.Find(m => m != null && m.Slot == slot);
                if (entry != null)
                    UpsertMetaSlot(new SaveFileIO(currentRoot), slot, entry.DisplayName, entry.Timestamp);
            }

            return true;
        }

        static long NowUnixSeconds()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        static string GameVersion()
        {
            string version = Application.version;
            return string.IsNullOrEmpty(version) ? "0.0.0" : version;
        }
    }
}
