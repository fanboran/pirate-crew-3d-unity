// 《跳棋乱斗》肉鸽核心玩法原型 —— 主逻辑与大地图战斗引擎

(() => {
  const { MODES, WEAPONS, FRAME_TEMPLATES, THEMES, REWARD_TYPES } = window.RL_DATA;
  const UNLOCK_KEY = 'checkers_brawl_rl_unlocks_v1';

  // ---------------- 全局局内状态 ----------------
  const state = {
    phase: 'loadout', // 'loadout' | 'battle' | 'reward'
    chapter: 1,
    stage: 1,
    themeId: 'cloud',
    encounterType: 'normal', // 'normal' | 'elite' | 'boss'
    maxRevive: 10,
    reviveLeft: 10,
    nextUid: 1,
    nextFid: 1,
    units: [],  // { uid, name, maxHp }
    frames: [], // { fid, tplId, kind, weaponId?, modId?, name, icon?, scope, width, start, locked, color, ammo, evolutions: [] }
    swapIndex: null,
    inspectIndex: 0,
    unlocks: loadUnlocks(),
    pendingDoors: [],
  };

  // ---------------- 战斗运行时状态 ----------------
  const battle = {
    active: false,
    turn: 'player', // 'player' | 'resolving' | 'enemy'
    playerUnits: [],
    enemyUnits: [],
    barrels: [],     // 常驻炸药桶 { x, y, hp, radius, damage, knockback }
    projectiles: [], // 飞行弹体
    effects: [],     // 爆炸/电弧/火焰/文字
    selectedUid: null,
    actionMode: 'weapon', // 'jump' | 'weapon'
    selectedFrameId: null,
    hasJumped: false,
    mouse: { x: 500, y: 200, inside: false },
    shake: 0,
    rafId: null,
    lastTime: 0,
    waterY: 392,
  };

  const $ = (id) => document.getElementById(id);

  function loadUnlocks() {
    const defaults = {};
    FRAME_TEMPLATES.forEach((t) => {
      if (t.unlocked) defaults[t.tplId] = true;
    });
    try {
      const saved = JSON.parse(localStorage.getItem(UNLOCK_KEY) || '{}');
      return { ...defaults, ...saved };
    } catch {
      return defaults;
    }
  }

  function saveUnlocks() {
    try {
      localStorage.setItem(UNLOCK_KEY, JSON.stringify(state.unlocks));
    } catch {
      // 忽略本地存储受限环境
    }
  }

  function unlockTemplate(tplId) {
    if (!state.unlocks[tplId]) {
      state.unlocks[tplId] = true;
      saveUnlocks();
      const tpl = FRAME_TEMPLATES.find((t) => t.tplId === tplId);
      if (tpl) showToast(`🔓 局外新解锁：${tpl.name}`);
    }
  }

  // ---------------- 核心拓扑：首尾循环覆盖框计算 ----------------
  function getCoveredIndices(frame, count) {
    if (count <= 0) return [];
    if (frame.scope === 'team' || frame.width >= count) {
      return Array.from({ length: count }, (_, i) => i);
    }
    const indices = [];
    const s = ((frame.start % count) + count) % count;
    for (let i = 0; i < frame.width; i++) {
      indices.push((s + i) % count);
    }
    return indices;
  }

  function getFramesForUnitIndex(unitIdx) {
    const count = state.units.length;
    return state.frames.filter((f) => getCoveredIndices(f, count).includes(unitIdx));
  }

  // 计算某棋子拿到的最终武器属性（叠加武器构筑树 + 罩住该棋子的所有破规/机制框）
  function resolveWeaponForUnit(weaponFrame, unitIdx) {
    const base = WEAPONS[weaponFrame.weaponId];
    let resolved = { ...base };
    // 1. 武器自身构筑树节点
    (weaponFrame.evolutions || []).forEach((evoId) => {
      const node = (base.tree || []).find((n) => n.id === evoId);
      if (node && node.apply) resolved = node.apply(resolved);
    });
    // 2. 罩住该棋子的破规/机制框
    const mods = getFramesForUnitIndex(unitIdx).filter((f) => f.kind === 'modifier');
    resolved.activeMods = mods.map((m) => m.icon);
    resolved.freeAmmo = false;
    mods.forEach((m) => {
      if (m.modId === 'forcePoint' && resolved.mode === MODES.THROW) {
        resolved.mode = MODES.POINT;
      }
      if (m.modId === 'infiniteAmmo') {
        resolved.freeAmmo = true;
      }
      if (m.modId === 'splitPlus2') {
        resolved.splitCount = (resolved.splitCount || 0) + 2;
      }
      if (m.modId === 'echoBlast') {
        resolved.echoBlast = true;
      }
    });
    return resolved;
  }

  function unitHasModifier(unitIdx, modId) {
    return getFramesForUnitIndex(unitIdx).some((f) => f.kind === 'modifier' && f.modId === modId);
  }

  function createFrameFromTemplate(tpl, start = 0) {
    return {
      fid: state.nextFid++,
      tplId: tpl.tplId,
      kind: tpl.kind,
      weaponId: tpl.weaponId || null,
      modId: tpl.modId || null,
      name: tpl.name,
      icon: tpl.icon || (tpl.weaponId ? WEAPONS[tpl.weaponId].icon : '🧩'),
      scope: tpl.scope,
      width: tpl.width,
      start,
      locked: !!tpl.locked,
      color: tpl.color,
      ammo: tpl.ammo !== undefined ? tpl.ammo : Infinity,
      shortDesc: tpl.shortDesc || (tpl.weaponId ? WEAPONS[tpl.weaponId].shortDesc : ''),
      evolutions: [],
    };
  }

  // ---------------- 初始化一局 ----------------
  function startNewRun() {
    state.chapter = 1;
    state.stage = 1;
    state.themeId = 'cloud';
    state.encounterType = 'normal';
    state.maxRevive = 10;
    state.reviveLeft = 10;
    state.nextUid = 1;
    state.nextFid = 1;
    state.swapIndex = null;
    state.inspectIndex = 0;

    state.units = [
      { uid: state.nextUid++, name: '1号', maxHp: 100 },
      { uid: state.nextUid++, name: '2号', maxHp: 100 },
      { uid: state.nextUid++, name: '3号', maxHp: 100 },
      { uid: state.nextUid++, name: '4号', maxHp: 100 },
    ];

    const byId = (id) => FRAME_TEMPLATES.find((t) => t.tplId === id);
    state.frames = [
      createFrameFromTemplate(byId('f_cherry_team'), 0),
      createFrameFromTemplate(byId('f_molotov_3'), 2),     // 默认直接演示首尾循环：[3号, 4号, 1号]
      createFrameFromTemplate(byId('f_barrel_2'), 0),      // [1号, 2号]
      createFrameFromTemplate(byId('f_anchor_unit_lock'), 1), // 焊死在 2号
      createFrameFromTemplate(byId('m_point_cast_2'), 3),  // 首尾循环：[4号, 1号] 投掷变任意选点！
    ];

    switchPhase('loadout');
    renderAll();
  }

  function switchPhase(phase) {
    state.phase = phase;
    $('viewLoadout').classList.toggle('active', phase === 'loadout');
    $('viewBattle').classList.toggle('active', phase === 'battle');
    $('viewReward').classList.toggle('active', phase === 'reward');

    const toggleBtn = $('btnTogglePhase');
    if (phase === 'loadout') {
      toggleBtn.textContent = '⚔️ 进入战斗';
      toggleBtn.style.display = '';
      stopBattleLoop();
    } else if (phase === 'battle') {
      toggleBtn.textContent = '🔧 回编成盘';
      toggleBtn.style.display = '';
    } else {
      toggleBtn.style.display = 'none';
      stopBattleLoop();
    }
    renderHeader();
  }

  // ---------------- 顶部与编成盘面渲染 ----------------
  function renderHeader() {
    const theme = THEMES[state.themeId];
    const badge = state.encounterType === 'boss' ? ' · 👹 Boss' : state.encounterType === 'elite' ? ' · 👑 精英' : '';
    $('stageMeta').textContent = `第 ${state.chapter} 章 · 第 ${state.stage} 关 · ${theme.icon} ${theme.name}${badge}`;

    const pipsEl = $('revivePips');
    pipsEl.innerHTML = '';
    for (let i = 0; i < state.maxRevive; i++) {
      const pip = document.createElement('span');
      pip.className = 'revive-pip' + (i < state.reviveLeft ? (state.reviveLeft <= 2 ? ' filled danger' : ' filled') : '');
      pipsEl.appendChild(pip);
    }
    $('reviveNum').textContent = `${state.reviveLeft}/${state.maxRevive}`;
  }

  function renderLoadout() {
    const count = state.units.length;
    const stackEl = $('framesStack');
    const rowEl = $('unitsRow');
    stackEl.innerHTML = '';
    rowEl.innerHTML = '';

    if (count === 0) {
      rowEl.innerHTML = '<div class="inspector-title">全队已永久阵亡，请点击右上角「重开一局」</div>';
      return;
    }

    const colTemplate = `repeat(${count}, minmax(105px, 1fr))`;

    // 渲染每一个覆盖框轨道
    state.frames.forEach((frame) => {
      const track = document.createElement('div');
      track.className = 'frame-track';
      track.style.gridTemplateColumns = colTemplate;

      const indices = getCoveredIndices(frame, count);
      // 拆分为连续段（支持首尾循环时拆成右段 + 左段）
      const segments = splitIntoContiguousSegments(indices, count);

      segments.forEach((seg, segIdx) => {
        const pill = document.createElement('div');
        pill.className = 'frame-pill' + (frame.locked ? ' is-locked' : '');
        if (segments.length > 1) {
          pill.classList.add(segIdx === 0 ? 'wrap-part-left' : 'wrap-part-right');
        }
        pill.style.background = frame.color;
        pill.style.gridColumn = `${seg.start + 1} / span ${seg.len}`;

        const isPrimarySeg = segIdx === 0;
        const ammoStr = frame.kind === 'weapon'
          ? (frame.ammo === Infinity ? '∞' : `×${frame.ammo}`)
          : '';
        const evoStr = frame.evolutions.length > 0 ? `🌳${frame.evolutions.length}` : '';

        if (isPrimarySeg) {
          pill.innerHTML = `
            <div class="frame-main" title="${frame.name}：${frame.shortDesc}">
              <span>${frame.locked ? '🔒' : ''}${frame.icon}</span>
              <span>${frame.name}</span>
              ${ammoStr ? `<span class="ammo-tag">${ammoStr}</span>` : ''}
              ${evoStr ? `<span class="evo-tag">${evoStr}</span>` : ''}
            </div>
            <div class="frame-controls"></div>
          `;
          const ctrl = pill.querySelector('.frame-controls');

          if (!frame.locked && frame.scope !== 'team' && frame.width < count) {
            const btnL = document.createElement('button');
            btnL.className = 'mini-btn';
            btnL.textContent = '◀';
            btnL.title = '左移（支持首尾循环）';
            btnL.onclick = (e) => {
              e.stopPropagation();
              frame.start = (frame.start - 1 + count) % count;
              renderLoadout();
            };
            const btnR = document.createElement('button');
            btnR.className = 'mini-btn';
            btnR.textContent = '▶';
            btnR.title = '右移（支持首尾循环）';
            btnR.onclick = (e) => {
              e.stopPropagation();
              frame.start = (frame.start + 1) % count;
              renderLoadout();
            };
            ctrl.append(btnL, btnR);
          }

          if (frame.kind === 'weapon') {
            const btnEvo = document.createElement('button');
            btnEvo.className = 'mini-btn';
            btnEvo.textContent = '🌳';
            btnEvo.title = '打开武器构筑树（体验使用方式级质变）';
            btnEvo.onclick = (e) => {
              e.stopPropagation();
              openEvolutionModal(frame);
            };
            ctrl.append(btnEvo);
          }
        } else {
          pill.innerHTML = `<div class="frame-main"><span>↺ ${frame.icon} ${frame.name}</span></div>`;
        }

        track.appendChild(pill);
      });

      stackEl.appendChild(track);
    });

    // 渲染横排棋子
    rowEl.style.gridTemplateColumns = colTemplate;
    state.units.forEach((u, idx) => {
      const card = document.createElement('div');
      card.className = 'unit-card' + (state.swapIndex === idx ? ' swap-selected' : '');

      const covered = getFramesForUnitIndex(idx);
      const badgesHtml = covered.map((f) => `<span class="unit-badge" title="${f.name}">${f.icon}</span>`).join('');

      card.innerHTML = `
        <span class="unit-index">#${idx + 1}</span>
        <div class="unit-pawn">
          <div class="pawn-head"></div>
          <div class="pawn-body"></div>
        </div>
        <div class="unit-hp">♥ ${u.maxHp}</div>
        <div class="unit-badges">${badgesHtml}</div>
      `;

      card.onmouseenter = () => {
        state.inspectIndex = idx;
        renderInspector();
      };
      card.onclick = () => {
        state.inspectIndex = idx;
        if (state.swapIndex === null) {
          state.swapIndex = idx;
        } else if (state.swapIndex === idx) {
          state.swapIndex = null;
        } else {
          const tmp = state.units[state.swapIndex];
          state.units[state.swapIndex] = state.units[idx];
          state.units[idx] = tmp;
          state.swapIndex = null;
        }
        renderLoadout();
      };
      rowEl.appendChild(card);
    });

    renderInspector();
  }

  function splitIntoContiguousSegments(indices, count) {
    if (indices.length === 0) return [];
    const set = new Set(indices);
    const segments = [];
    let i = 0;
    while (i < count) {
      if (!set.has(i)) {
        i++;
        continue;
      }
      const start = i;
      while (i < count && set.has(i)) i++;
      segments.push({ start, len: i - start });
    }
    return segments;
  }

  function renderInspector() {
    const el = $('loadoutInspector');
    const idx = Math.min(state.inspectIndex, state.units.length - 1);
    if (idx < 0) return;
    const u = state.units[idx];
    const covered = getFramesForUnitIndex(idx);
    const weaponFrames = covered.filter((f) => f.kind === 'weapon');
    const modFrames = covered.filter((f) => f.kind === 'modifier');

    const chips = [];
    chips.push(`<span class="inspector-chip">棋子 #${idx + 1}（${u.name}）</span>`);
    weaponFrames.forEach((wf) => {
      const rw = resolveWeaponForUnit(wf, idx);
      const modeTag = rw.mode === MODES.POINT ? '🎯任意选点' : rw.mode === MODES.PLACE ? '📦放置' : rw.mode === MODES.VOODOO ? '🪆锁定抛飞' : '↷抛投';
      const ammoTag = rw.freeAmmo || wf.ammo === Infinity ? '∞' : `×${wf.ammo}`;
      chips.push(`<span class="inspector-chip">${rw.icon} ${rw.name} [${modeTag} · ${ammoTag}]</span>`);
    });
    modFrames.forEach((mf) => {
      chips.push(`<span class="inspector-chip" style="background:#fff4d4">${mf.icon} ${mf.name}：${mf.shortDesc}</span>`);
    });

    el.innerHTML = chips.join('');
  }

  function renderAll() {
    renderHeader();
    if (state.phase === 'loadout') renderLoadout();
  }

  // ---------------- 武器构筑树弹窗 ----------------
  function openEvolutionModal(weaponFrame) {
    const base = WEAPONS[weaponFrame.weaponId];
    $('modalTitle').textContent = `🌳 ${base.icon} ${base.name} · 构筑树质变`;
    const body = $('modalBody');
    body.innerHTML = `<div class="hint">点击任意分支立即切换/体验「使用方式级质变」或常数强化：</div>`;

    (base.tree || []).forEach((node) => {
      const owned = weaponFrame.evolutions.includes(node.id);
      const row = document.createElement('div');
      row.className = 'evo-node' + (owned ? ' owned' : '');
      row.innerHTML = `
        <div>
          <div style="font-weight:800;font-size:13px;">${node.icon} ${node.name} <span class="pill-tag">${node.tag}</span></div>
          <div style="font-size:12px;color:#685d50;margin-top:3px;">${node.desc}</div>
        </div>
      `;
      const btn = document.createElement('button');
      btn.className = 'btn btn-sm' + (owned ? '' : ' btn-primary');
      btn.textContent = owned ? '已激活（取消）' : '激活质变';
      btn.onclick = () => {
        if (owned) {
          weaponFrame.evolutions = weaponFrame.evolutions.filter((x) => x !== node.id);
        } else {
          weaponFrame.evolutions.push(node.id);
        }
        renderLoadout();
        openEvolutionModal(weaponFrame);
      };
      row.appendChild(btn);
      body.appendChild(row);
    });

    openModal();
  }

  function openCodexModal() {
    $('modalTitle').textContent = '📖 局外解锁池（武器框 & 破规道具）';
    const body = $('modalBody');
    body.innerHTML = '<div class="hint">通关、阵亡消耗复活额度等行为会自动解锁新武器与破规框，永久加入后续闯关掉落池。</div>';

    FRAME_TEMPLATES.forEach((tpl) => {
      const unlocked = !!state.unlocks[tpl.tplId];
      const row = document.createElement('div');
      row.className = 'codex-row' + (unlocked ? '' : ' locked');
      const icon = tpl.icon || (tpl.weaponId ? WEAPONS[tpl.weaponId].icon : '🧩');
      row.innerHTML = `
        <div>
          <strong>${unlocked ? icon : '🔒'} ${tpl.name}</strong>
          <span class="pill-tag">${tpl.scope === 'team' ? '全队' : tpl.width + '格框'}</span>
          ${tpl.locked ? '<span class="pill-tag">焊死</span>' : ''}
          <div style="color:#685d50;margin-top:2px;">${unlocked ? (tpl.shortDesc || WEAPONS[tpl.weaponId].shortDesc) : (tpl.unlockHint || '继续闯关解锁')}</div>
        </div>
        <span style="font-weight:800;color:${unlocked ? '#3f6e38' : '#7a6f62'}">${unlocked ? '已解锁' : '未解锁'}</span>
      `;
      body.appendChild(row);
    });
    openModal();
  }

  function openModal() {
    $('modalOverlay').classList.add('open');
    $('modalOverlay').setAttribute('aria-hidden', 'false');
  }

  function closeModal() {
    $('modalOverlay').classList.remove('open');
    $('modalOverlay').setAttribute('aria-hidden', 'true');
  }

  // ---------------- 大地图回合制战斗引擎 ----------------
  function enterBattle() {
    if (state.units.length === 0) {
      showToast('已无存活棋子，请重开一局');
      return;
    }
    switchPhase('battle');
    const theme = THEMES[state.themeId];
    const plats = theme.platforms;

    battle.active = true;
    battle.turn = 'player';
    battle.hasJumped = false;
    battle.projectiles = [];
    battle.effects = [];
    battle.barrels = [];
    battle.shake = 0;

    // 己方小队按横排站位散布在左半侧多座岛屿上（大地图空间站位）
    const leftPlats = plats.slice(0, Math.max(2, Math.ceil(plats.length / 2)));
    battle.playerUnits = state.units.map((u, idx) => {
      const p = leftPlats[idx % leftPlats.length];
      const frac = ((Math.floor(idx / leftPlats.length) + 1) / (Math.ceil(state.units.length / leftPlats.length) + 1));
      return {
        uid: u.uid,
        slotIdx: idx,
        name: u.name,
        team: 'player',
        x: p.x + 28 + frac * (p.w - 56),
        y: p.y,
        vx: 0,
        vy: 0,
        hp: u.maxHp,
        maxHp: u.maxHp,
        alive: true,
        grounded: true,
      };
    });

    // 敌方小队散布在右半侧高低平台上（随关卡与精英/Boss递增）
    const rightPlats = plats.slice(Math.floor(plats.length / 2));
    const enemyCount = state.encounterType === 'boss' ? 4 : state.encounterType === 'elite' ? 4 : Math.min(5, 2 + state.stage);
    const enemyHp = state.encounterType === 'boss' ? 115 : state.encounterType === 'elite' ? 95 : 70 + state.stage * 10;
    battle.enemyUnits = Array.from({ length: enemyCount }, (_, i) => {
      const p = rightPlats[i % rightPlats.length];
      const frac = ((Math.floor(i / rightPlats.length) + 1) / (Math.ceil(enemyCount / rightPlats.length) + 1));
      return {
        uid: 900 + i,
        name: state.encounterType === 'boss' && i === 0 ? 'BOSS' : `蓝${i + 1}`,
        team: 'enemy',
        x: p.x + 28 + frac * (p.w - 56),
        y: p.y,
        vx: 0,
        vy: 0,
        hp: state.encounterType === 'boss' && i === 0 ? enemyHp + 60 : enemyHp,
        maxHp: state.encounterType === 'boss' && i === 0 ? enemyHp + 60 : enemyHp,
        alive: true,
        grounded: true,
        isBoss: state.encounterType === 'boss' && i === 0,
      };
    });

    // 若全队带有「军火空投」框，开局自动投放 2 个炸药桶
    if (state.frames.some((f) => f.modId === 'barrelDrop')) {
      for (let i = 0; i < 2; i++) {
        const p = rightPlats[i % rightPlats.length];
        battle.barrels.push({
          x: p.x + p.w * (0.35 + i * 0.3),
          y: p.y,
          radius: 76,
          damage: 46,
          knockback: 380,
        });
      }
    }

    battle.selectedUid = battle.playerUnits[0]?.uid || null;
    battle.actionMode = 'weapon';
    pickDefaultWeaponForSelected();
    renderBattleHud();
    startBattleLoop();
    showToast('点击己方红棋子，可跳 1 次 + 用武器 1 次');
  }

  function getSelectedUnit() {
    return battle.playerUnits.find((u) => u.uid === battle.selectedUid && u.alive) || null;
  }

  function pickDefaultWeaponForSelected() {
    const u = getSelectedUnit();
    if (!u) {
      battle.selectedFrameId = null;
      return;
    }
    const wFrames = getFramesForUnitIndex(u.slotIdx).filter((f) => f.kind === 'weapon');
    const usable = wFrames.find((f) => f.ammo > 0 || resolveWeaponForUnit(f, u.slotIdx).freeAmmo);
    battle.selectedFrameId = usable ? usable.fid : (wFrames[0]?.fid || null);
  }

  function renderBattleHud() {
    const pill = $('turnPill');
    if (battle.turn === 'player') {
      pill.className = 'turn-pill';
      pill.textContent = '红方回合 · 任选 1 名棋子移动(1次) + 出手(1次)';
    } else if (battle.turn === 'enemy') {
      pill.className = 'turn-pill enemy';
      pill.textContent = '蓝方回合 · 敌方全员同步高速行动中…';
    } else {
      pill.className = 'turn-pill';
      pill.textContent = '物理结算中…';
    }

    const jumpBtn = $('btnModeJump');
    jumpBtn.textContent = `⤴ 跳跃 (${battle.hasJumped ? 0 : 1}/1)`;
    jumpBtn.disabled = battle.turn !== 'player' || battle.hasJumped;
    jumpBtn.classList.toggle('btn-active', battle.actionMode === 'jump' && !battle.hasJumped);
    $('btnEndTurn').disabled = battle.turn !== 'player';

    const bar = $('battleWeaponBar');
    bar.innerHTML = '';
    const u = getSelectedUnit();
    if (!u) {
      bar.innerHTML = '<div class="weapon-bar-empty">点击画布上的一名己方红色棋子开始操作</div>';
      return;
    }

    const wFrames = getFramesForUnitIndex(u.slotIdx).filter((f) => f.kind === 'weapon');
    if (wFrames.length === 0) {
      bar.innerHTML = '<div class="weapon-bar-empty">该棋子未被任何武器框罩住！</div>';
      return;
    }

    wFrames.forEach((wf) => {
      const rw = resolveWeaponForUnit(wf, u.slotIdx);
      const isFree = rw.freeAmmo || wf.ammo === Infinity;
      const depleted = !isFree && wf.ammo <= 0;
      const slot = document.createElement('div');
      slot.className = 'weapon-slot' +
        (battle.actionMode === 'weapon' && battle.selectedFrameId === wf.fid ? ' selected' : '') +
        (depleted ? ' depleted' : '');

      const modeLabel = rw.mode === MODES.POINT ? '🎯选点' : rw.mode === MODES.PLACE ? '📦放置' : rw.mode === MODES.VOODOO ? '🪆锁定' : '↷抛投';
      const modIcons = rw.activeMods.length ? ' ' + rw.activeMods.join('') : '';
      slot.innerHTML = `
        <span class="ws-icon">${rw.icon}</span>
        <div class="ws-info">
          <span class="ws-name">${rw.name}${modIcons}</span>
          <span class="ws-meta">${modeLabel} · ${isFree ? '∞' : `余 ${wf.ammo}`}</span>
        </div>
      `;
      slot.onclick = () => {
        if (depleted || battle.turn !== 'player') return;
        battle.actionMode = 'weapon';
        battle.selectedFrameId = wf.fid;
        renderBattleHud();
      };
      bar.appendChild(slot);
    });
  }

  function showToast(msg) {
    const el = $('battleToast');
    el.textContent = msg;
    el.classList.add('show');
    clearTimeout(el._timer);
    el._timer = setTimeout(() => el.classList.remove('show'), 2200);
  }

  // ---------------- 战斗主循环与物理 ----------------
  function startBattleLoop() {
    stopBattleLoop();
    battle.lastTime = performance.now();
    const tick = (now) => {
      const dt = Math.min(0.033, (now - battle.lastTime) / 1000);
      battle.lastTime = now;
      updateBattle(dt);
      drawBattle();
      battle.rafId = requestAnimationFrame(tick);
    };
    battle.rafId = requestAnimationFrame(tick);
  }

  function stopBattleLoop() {
    if (battle.rafId) {
      cancelAnimationFrame(battle.rafId);
      battle.rafId = null;
    }
  }

  function findPlatformSurface(x, prevY, nextY) {
    const plats = THEMES[state.themeId].platforms;
    for (const p of plats) {
      if (x >= p.x && x <= p.x + p.w) {
        if (prevY <= p.y + 8 && nextY >= p.y) {
          return p;
        }
      }
    }
    return null;
  }

  function isInsidePlatform(x, y) {
    const plats = THEMES[state.themeId].platforms;
    return plats.find((p) => x >= p.x && x <= p.x + p.w && y >= p.y && y <= p.y + p.h);
  }

  function updateBattle(dt) {
    if (battle.shake > 0) battle.shake = Math.max(0, battle.shake - dt * 28);

    // 1. 更新所有单位物理（跳跃、击退抛飞、落水即死）
    const allUnits = [...battle.playerUnits, ...battle.enemyUnits];
    let anyMoving = false;
    allUnits.forEach((u) => {
      if (!u.alive) return;
      if (!u.grounded || Math.abs(u.vx) > 2 || Math.abs(u.vy) > 2) {
        anyMoving = true;
        const prevY = u.y;
        u.vy += 680 * dt;
        u.x += u.vx * dt;
        u.y += u.vy * dt;

        // 落地检测
        if (u.vy >= 0) {
          const plat = findPlatformSurface(u.x, prevY, u.y);
          if (plat) {
            u.y = plat.y;
            u.vy = 0;
            u.vx *= 0.45;
            if (Math.abs(u.vx) < 16) u.vx = 0;
            u.grounded = true;
            if (u.voodooLandBomb) {
              u.voodooLandBomb = false;
              triggerExplosion(u.x, u.y - 10, 52, 26, 260, '#7c4d85');
            }
          } else {
            u.grounded = false;
          }
        }

        // 越界/落水即死
        if (u.y >= battle.waterY || u.x < -30 || u.x > 1030) {
          killUnit(u, true);
        }
      }
    });

    // 2. 更新弹体
    for (let i = battle.projectiles.length - 1; i >= 0; i--) {
      const pr = battle.projectiles[i];
      anyMoving = true;
      const prevY = pr.y;
      pr.vy += pr.gravity * dt;
      pr.x += pr.vx * dt;
      pr.y += pr.vy * dt;
      pr.life += dt;

      // 巨石碾压沿途撞飞敌人
      if (pr.weapon.isBoulder) {
        allUnits.forEach((u) => {
          if (!u.alive || u.uid === pr.ownerUid) return;
          if (Math.hypot(u.x - pr.x, (u.y - 16) - pr.y) < 26) {
            damageUnit(u, pr.weapon.damage, pr.vx * 0.75, -240);
            pr.vx *= 0.85;
          }
        });
      }

      // 命中单位检测（非巨石、发射后 0.08s 生效防误炸自己）
      let hitSomething = false;
      if (!pr.weapon.isBoulder && pr.life > 0.08) {
        for (const u of allUnits) {
          if (!u.alive) continue;
          if (Math.hypot(u.x - pr.x, (u.y - 16) - pr.y) < 20) {
            hitSomething = true;
            break;
          }
        }
      }

      // 命中地形检测
      const plat = pr.vy >= 0 ? findPlatformSurface(pr.x, prevY, pr.y) : isInsidePlatform(pr.x, pr.y);
      if (plat || hitSomething) {
        if (plat && pr.bouncesLeft > 0 && !hitSomething) {
          pr.y = plat.y - 2;
          pr.vy = -Math.abs(pr.vy) * 0.52;
          pr.vx *= 0.76;
          pr.bouncesLeft--;
          if (pr.weapon.bounceBlast) {
            triggerExplosion(pr.x, pr.y, 38, 14, 160, pr.weapon.color);
          }
        } else {
          resolveProjectileImpact(pr, false);
          battle.projectiles.splice(i, 1);
          continue;
        }
      }

      // 落水检测
      if (pr.y >= battle.waterY || pr.x < -40 || pr.x > 1040) {
        resolveProjectileImpact(pr, true);
        battle.projectiles.splice(i, 1);
      }
    }

    // 3. 更新特效
    for (let i = battle.effects.length - 1; i >= 0; i--) {
      const ef = battle.effects[i];
      ef.t += dt;
      if (ef.t >= ef.dur) {
        if (ef.onDone) ef.onDone();
        battle.effects.splice(i, 1);
      }
    }

    // 4. 胜负与回合流转检查
    if (battle.turn === 'resolving' && !anyMoving && battle.projectiles.length === 0 && battle.effects.every((e) => !e.blocking)) {
      if (!checkBattleEnd()) {
        runEnemyTurn();
      }
    } else if (battle.turn === 'enemy' && !anyMoving && battle.projectiles.length === 0 && battle.effects.every((e) => !e.blocking)) {
      if (!checkBattleEnd()) {
        battle.turn = 'player';
        battle.hasJumped = false;
        if (!getSelectedUnit()) {
          battle.selectedUid = battle.playerUnits.find((u) => u.alive)?.uid || null;
          pickDefaultWeaponForSelected();
        }
        renderBattleHud();
      }
    }
  }

  function resolveProjectileImpact(pr, inWater) {
    const w = pr.weapon;
    if (inWater) {
      spawnEffect('splash', pr.x, battle.waterY, 44, '#8fd2e8', 0.45);
      if (w.shockWater) {
        // 电池板落水短路触发大范围雷击！
        triggerExplosion(pr.x, battle.waterY - 12, 115, w.damage + 16, 260, '#38c7a3');
        spawnFloatText(pr.x, battle.waterY - 36, '⚡短路加重!', '#1f7a63');
      }
      return;
    }

    if (w.deployBarrelOnLand) {
      battle.barrels.push({ x: pr.x, y: pr.y, radius: w.radius, damage: w.damage, knockback: w.knockback });
      spawnFloatText(pr.x, pr.y - 20, '🛢️ 部署', '#8f3b26');
      return;
    }

    if (w.isBoulder && !w.explodeOnStop) {
      spawnEffect('ring', pr.x, pr.y, 28, '#6e655c', 0.3);
      return;
    }

    // 赌徒骰组当场掷骰
    let finalDmg = w.damage;
    if (w.isDice) {
      const roll = Math.floor(Math.random() * 6) + 1;
      if (roll === 1 && !w.noDud) {
        spawnFloatText(pr.x, pr.y - 24, '🎲 掷出 1 · 哑弹!', '#7a6f62');
        return;
      } else if (roll === 6) {
        finalDmg = w.damage * 2;
        spawnFloatText(pr.x, pr.y - 36, '🎲 满面暴击!', '#b88328');
        if (w.critAnchor) {
          dropAnchorAt(pr.x, pr.y, WEAPONS.anchor, pr.ownerUid);
        }
      } else {
        finalDmg = Math.round((w.damage * roll) / 4);
        spawnFloatText(pr.x, pr.y - 28, `🎲 掷出 ${roll}`, '#b88328');
      }
    }

    triggerExplosion(pr.x, pr.y, w.radius, finalDmg, w.knockback, w.color);

    // 莫洛托夫蔓延火焰
    if (w.fireSegments) {
      for (let s = 1; s <= w.fireSegments; s++) {
        const dx = (s % 2 === 0 ? 1 : -1) * Math.ceil(s / 2) * 28;
        spawnEffect('fire', pr.x + dx, pr.y, 24, '#f07824', 0.55);
        damageArea(pr.x + dx, pr.y, 26, 10, 120);
      }
    }
    if (w.spawnBarrels) {
      battle.barrels.push({ x: pr.x, y: pr.y, radius: 76, damage: 46, knockback: 380 });
    }

    // 串联电弧
    if (w.chainTargets) {
      const target = battle.enemyUnits.find((e) => e.alive && Math.hypot(e.x - pr.x, e.y - pr.y) < 160 && Math.hypot(e.x - pr.x, e.y - pr.y) > 15);
      if (target) {
        spawnEffect('arc', pr.x, pr.y, 0, '#2c8a72', 0.32, { tx: target.x, ty: target.y - 16 });
        damageUnit(target, 16, 0, -140);
      }
    }

    // 分裂弹（来自构筑树或「子母分裂框」）
    if (w.splitCount && !pr.isChild) {
      for (let k = 0; k < w.splitCount; k++) {
        const angle = -Math.PI * (0.25 + (0.5 * k) / Math.max(1, w.splitCount - 1));
        const spd = 210 + Math.random() * 80;
        battle.projectiles.push({
          x: pr.x,
          y: pr.y - 8,
          vx: Math.cos(angle) * spd,
          vy: Math.sin(angle) * spd,
          gravity: 620,
          bouncesLeft: 1,
          life: 0,
          isChild: true,
          ownerUid: pr.ownerUid,
          weapon: { ...w, damage: Math.round(w.damage * 0.55), radius: 36, splitCount: 0, echoBlast: false },
        });
      }
    }

    // 回响引信（延迟二次引爆）
    if (w.echoBlast && !pr.isChild) {
      battle.effects.push({
        type: 'delay',
        x: pr.x,
        y: pr.y,
        t: 0,
        dur: 0.42,
        blocking: true,
        onDone: () => triggerExplosion(pr.x, pr.y, w.radius + 10, Math.round(finalDmg * 0.8), w.knockback, '#e85d35'),
      });
    }
  }

  function triggerExplosion(cx, cy, radius, damage, knockback, color) {
    battle.shake = Math.min(12, battle.shake + 7);
    spawnEffect('ring', cx, cy, radius, color, 0.36);
    damageArea(cx, cy, radius, damage, knockback);

    // 连锁引爆常驻炸药桶！
    for (let i = battle.barrels.length - 1; i >= 0; i--) {
      const b = battle.barrels[i];
      if (Math.hypot(b.x - cx, b.y - cy) <= radius + 18) {
        battle.barrels.splice(i, 1);
        battle.effects.push({
          type: 'delay',
          x: b.x,
          y: b.y,
          t: 0,
          dur: 0.14,
          blocking: true,
          onDone: () => {
            spawnFloatText(b.x, b.y - 34, '💥 连锁殉爆!', '#c93822');
            triggerExplosion(b.x, b.y, b.radius, b.damage, b.knockback, '#d9483b');
          },
        });
      }
    }
  }

  function damageArea(cx, cy, radius, damage, knockback) {
    const all = [...battle.playerUnits, ...battle.enemyUnits];
    all.forEach((u) => {
      if (!u.alive) return;
      const dist = Math.hypot(u.x - cx, (u.y - 16) - cy);
      if (dist <= radius) {
        const falloff = Math.max(0.25, 1 - dist / radius);
        const dmg = Math.round(damage * falloff);
        const dir = u.x >= cx ? 1 : -1;
        const kx = dir * knockback * falloff * 0.65;
        const ky = -(knockback * falloff * 0.85 + 110);
        damageUnit(u, dmg, kx, ky);
      }
    });
  }

  function damageUnit(u, dmg, kx, ky) {
    if (!u.alive) return;
    u.hp -= dmg;
    u.vx += kx;
    u.vy = Math.min(u.vy, ky);
    u.grounded = false;
    spawnFloatText(u.x, u.y - 34, `-${dmg}`, u.team === 'enemy' ? '#cf4336' : '#2f6db0');
    if (u.hp <= 0) {
      killUnit(u, false);
    }
  }

  function killUnit(u, drowned) {
    if (!u.alive) return;
    u.alive = false;
    u.hp = 0;
    spawnFloatText(u.x, Math.min(u.y - 20, battle.waterY - 26), drowned ? '🌊 落水阵亡' : '☠️ 阵亡', '#27221d');
    if (drowned) spawnEffect('splash', u.x, battle.waterY, 52, '#8fd2e8', 0.5);

    // 亡语自爆框检测
    if (u.team === 'player' && unitHasModifier(u.slotIdx, 'deathBomb')) {
      triggerExplosion(u.x, Math.min(u.y, battle.waterY - 20), 82, 48, 340, '#524943');
    }
  }

  function spawnEffect(type, x, y, radius, color, dur, extra = {}) {
    battle.effects.push({ type, x, y, radius, color, dur, t: 0, ...extra });
  }

  function spawnFloatText(x, y, text, color) {
    battle.effects.push({ type: 'text', x, y, text, color, t: 0, dur: 0.95 });
  }

  function dropAnchorAt(tx, ty, weapon, ownerUid) {
    battle.projectiles.push({
      x: tx,
      y: 12,
      vx: 0,
      vy: 560,
      gravity: 220,
      bouncesLeft: 0,
      life: 0.2,
      ownerUid,
      weapon: { ...weapon, mode: MODES.POINT },
    });
  }

  // ---------------- 玩家画布交互 ----------------
  const canvas = $('battleCanvas');
  const ctx = canvas.getContext('2d');

  function getCanvasPos(e) {
    const rect = canvas.getBoundingClientRect();
    return {
      x: ((e.clientX - rect.left) / rect.width) * canvas.width,
      y: ((e.clientY - rect.top) / rect.height) * canvas.height,
    };
  }

  canvas.addEventListener('mousemove', (e) => {
    const pos = getCanvasPos(e);
    battle.mouse.x = pos.x;
    battle.mouse.y = pos.y;
    battle.mouse.inside = true;
  });
  canvas.addEventListener('mouseleave', () => {
    battle.mouse.inside = false;
  });

  canvas.addEventListener('click', (e) => {
    if (battle.turn !== 'player') return;
    const pos = getCanvasPos(e);

    // 先检查是否点中另一名己方棋子（切换选中棋子）
    const clickedAlly = battle.playerUnits.find((u) => u.alive && Math.hypot(u.x - pos.x, (u.y - 16) - pos.y) < 24);
    if (clickedAlly && clickedAlly.uid !== battle.selectedUid && !battle.hasJumped) {
      battle.selectedUid = clickedAlly.uid;
      battle.actionMode = 'weapon';
      pickDefaultWeaponForSelected();
      renderBattleHud();
      return;
    }

    const u = getSelectedUnit();
    if (!u) return;

    // 跳跃移动
    if (battle.actionMode === 'jump' && !battle.hasJumped) {
      const vel = computeThrowVelocity(u.x, u.y - 16, pos.x, pos.y, 380);
      u.vx = vel.vx;
      u.vy = vel.vy;
      u.grounded = false;
      battle.hasJumped = true;
      battle.actionMode = 'weapon';
      renderBattleHud();
      return;
    }

    // 使用武器
    const wf = state.frames.find((f) => f.fid === battle.selectedFrameId);
    if (!wf) return;
    const rw = resolveWeaponForUnit(wf, u.slotIdx);
    const isFree = rw.freeAmmo || wf.ammo === Infinity;
    if (!isFree && wf.ammo <= 0) {
      showToast('该武器框弹药已耗尽！');
      return;
    }

    if (rw.mode === MODES.THROW) {
      const vel = computeThrowVelocity(u.x, u.y - 20, pos.x, pos.y, rw.maxSpeed || 540);
      battle.projectiles.push({
        x: u.x,
        y: u.y - 22,
        vx: vel.vx,
        vy: vel.vy,
        gravity: rw.gravity || 560,
        bouncesLeft: rw.bounces || 0,
        life: 0,
        ownerUid: u.uid,
        weapon: rw,
      });
    } else if (rw.mode === MODES.POINT) {
      // 任意选点：直接从高空定点砸落 / 引爆
      dropAnchorAt(pos.x, pos.y, rw, u.uid);
      if (rw.extraAnchors) {
        dropAnchorAt(pos.x - 46, pos.y, rw, u.uid);
        dropAnchorAt(pos.x + 46, pos.y, rw, u.uid);
      }
    } else if (rw.mode === MODES.PLACE) {
      const dist = Math.hypot(pos.x - u.x, pos.y - u.y);
      if (dist > (rw.placeRange || 170)) {
        showToast('超出放置范围，请在虚线圈内点击');
        return;
      }
      const plat = THEMES[state.themeId].platforms.find((p) => pos.x >= p.x && pos.x <= p.x + p.w);
      if (!plat) {
        showToast('炸药桶必须放在岛屿地面上');
        return;
      }
      const cnt = rw.placeCount || 1;
      for (let i = 0; i < cnt; i++) {
        battle.barrels.push({
          x: Math.min(plat.x + plat.w - 14, Math.max(plat.x + 14, pos.x + i * 24)),
          y: plat.y,
          radius: rw.radius,
          damage: rw.damage,
          knockback: rw.knockback,
        });
      }
    } else if (rw.mode === MODES.VOODOO) {
      const target = battle.enemyUnits.find((en) => en.alive && Math.hypot(en.x - pos.x, (en.y - 16) - pos.y) < 34);
      if (!target) {
        showToast('请点击锁定一名敌方蓝色棋子');
        return;
      }
      const dir = target.x >= u.x ? 1 : -1;
      target.vx = dir * 270;
      target.vy = -390;
      target.grounded = false;
      if (rw.landExplode) target.voodooLandBomb = true;
      spawnFloatText(target.x, target.y - 36, '🪆 速度嫁接!', '#7c4d85');
    }

    if (!isFree) wf.ammo = Math.max(0, wf.ammo - 1);
    battle.turn = 'resolving';
    renderBattleHud();
  });

  function computeThrowVelocity(sx, sy, tx, ty, maxSpeed) {
    const dx = tx - sx;
    const dy = ty - sy;
    const dist = Math.hypot(dx, dy);
    const speed = Math.min(maxSpeed, Math.max(140, dist * 2.1));
    const angle = Math.atan2(dy - 55, dx);
    return {
      vx: Math.cos(angle) * speed,
      vy: Math.sin(angle) * speed,
    };
  }

  // ---------------- 敌方同步高速行动 ----------------
  function runEnemyTurn() {
    battle.turn = 'enemy';
    renderBattleHud();
    const aliveEnemies = battle.enemyUnits.filter((e) => e.alive);
    const alivePlayers = battle.playerUnits.filter((p) => p.alive);
    if (aliveEnemies.length === 0 || alivePlayers.length === 0) return;

    // 同步高速行动：选 1~2 名敌方棋子齐射，绝不拖延玩家等待
    const actors = aliveEnemies.slice(0, Math.min(aliveEnemies.length, state.encounterType === 'normal' ? 1 : 2));
    actors.forEach((en) => {
      const target = alivePlayers[Math.floor(Math.random() * alivePlayers.length)];
      // 小幅跳动调整站位
      en.vy = -140;
      en.grounded = false;

      // 计算带轻微随机误差的抛物线投掷
      const dx = target.x - en.x + (Math.random() - 0.5) * 58;
      const dy = target.y - en.y;
      const flightT = 0.85;
      const g = 560;
      const vx = dx / flightT;
      const vy = (dy - 0.5 * g * flightT * flightT) / flightT;

      battle.projectiles.push({
        x: en.x,
        y: en.y - 22,
        vx,
        vy,
        gravity: g,
        bouncesLeft: 0,
        life: 0,
        ownerUid: en.uid,
        weapon: { ...WEAPONS.cherry, damage: en.isBoss ? 34 : 22, radius: 50, color: '#2f6db0' },
      });
    });
  }

  // ---------------- 胜负与复活额度结算 ----------------
  function checkBattleEnd() {
    const alivePlayers = battle.playerUnits.filter((u) => u.alive);
    const aliveEnemies = battle.enemyUnits.filter((u) => u.alive);

    if (alivePlayers.length === 0) {
      battle.active = false;
      stopBattleLoop();
      showDefeatScreen();
      return true;
    }

    if (aliveEnemies.length === 0) {
      battle.active = false;
      stopBattleLoop();
      handleVictory();
      return true;
    }
    return false;
  }

  function handleVictory() {
    // 局外解锁示例：通过第 1 关解锁赌徒骰组
    unlockTemplate('f_dice_2_lock');

    const deadUnits = battle.playerUnits.filter((u) => !u.alive);
    const deadCount = deadUnits.length;
    let revivedCount = 0;
    const permLost = [];

    deadUnits.forEach((du) => {
      if (state.reviveLeft > 0) {
        state.reviveLeft--;
        revivedCount++;
      } else {
        permLost.push(du);
      }
    });

    if (revivedCount > 0) {
      // 局外解锁示例：消耗过复活额度解锁亡语自爆框
      unlockTemplate('m_martyr_3');
    }

    // 额度耗尽导致永久减员：从横排移除，并清理无处安放的单格物件
    if (permLost.length > 0) {
      const lostIds = new Set(permLost.map((d) => d.uid));
      state.units = state.units.filter((u) => !lostIds.has(u.uid));
      // 修正每个覆盖框的 start 防止越界
      state.frames.forEach((f) => {
        if (state.units.length > 0) f.start = f.start % state.units.length;
      });
    }

    switchPhase('reward');
    const summaryEl = $('rewardSummary');
    summaryEl.innerHTML = `
      <div>🏆 <strong>本关胜利！</strong>存活棋子已全员回满血。</div>
      <div>本关阵亡：<strong>${deadCount}</strong> 名 · 消耗复活额度：<strong>${revivedCount}</strong>（剩余 <strong>${state.reviveLeft}/${state.maxRevive}</strong>）
      ${permLost.length > 0 ? ` · <span style="color:#b8251c;">⚠️ 额度耗尽，${permLost.length} 名棋子永久减员，横排已缩短！</span>` : ''}
      </div>
    `;

    buildRewardChoices();
    $('rewardChoicesBlock').style.display = '';
    $('doorsBlock').style.display = 'none';
  }

  function showDefeatScreen() {
    switchPhase('reward');
    $('rewardSummary').innerHTML = `
      <div style="color:#b8251c;font-size:15px;">💀 <strong>全队覆灭 · 本局结束</strong></div>
      <div>止步于第 ${state.chapter} 章 · 第 ${state.stage} 关。已解锁的武器与破规框已永久保留在局外解锁池中。</div>
      <div style="margin-top:10px;"><button class="btn btn-primary" onclick="location.reload()">↺ 开启新一局</button></div>
    `;
    $('rewardChoicesBlock').style.display = 'none';
    $('doorsBlock').style.display = 'none';
  }

  function buildRewardChoices() {
    const grid = $('rewardCards');
    grid.innerHTML = '';

    const unlockedPool = FRAME_TEMPLATES.filter((t) => state.unlocks[t.tplId] && t.tplId !== 'f_cherry_team');
    const pick1 = unlockedPool[Math.floor(Math.random() * unlockedPool.length)];
    const modPool = unlockedPool.filter((t) => t.kind === 'modifier');
    const pick2 = modPool[Math.floor(Math.random() * modPool.length)] || unlockedPool[0];

    const choices = [
      {
        icon: pick1.icon || WEAPONS[pick1.weaponId].icon,
        title: `新覆盖框：${pick1.name}`,
        tags: [pick1.scope === 'team' ? '全队框' : `${pick1.width}格框`, pick1.locked ? '🔒焊死' : '可滑动'],
        desc: pick1.shortDesc || WEAPONS[pick1.weaponId].shortDesc,
        apply: () => {
          state.frames.push(createFrameFromTemplate(pick1, 0));
        },
      },
      {
        icon: pick2.icon || '🧩',
        title: `破规机制：${pick2.name}`,
        tags: [pick2.scope === 'team' ? '全队' : `${pick2.width}格`, pick2.locked ? '🔒焊死' : '可滑动'],
        desc: pick2.shortDesc || '改变被罩住棋子的武器规则',
        apply: () => {
          state.frames.push(createFrameFromTemplate(pick2, Math.floor(Math.random() * Math.max(1, state.units.length))));
        },
      },
      {
        icon: '♟️📦',
        title: '小队增援 + 弹药备件',
        tags: ['+1 棋子', '复活 +2', '全武器 +2 弹'],
        desc: '横排扩编 1 名新棋子，恢复 2 点复活额度，并为全部有限弹药武器框补充 2 发弹药。',
        apply: () => {
          if (state.units.length < 7) {
            state.units.push({ uid: state.nextUid++, name: `${state.nextUid - 1}号`, maxHp: 100 });
          }
          state.reviveLeft = Math.min(state.maxRevive, state.reviveLeft + 2);
          state.frames.forEach((f) => {
            if (f.kind === 'weapon' && f.ammo !== Infinity) f.ammo += 2;
          });
        },
      },
    ];

    choices.forEach((c) => {
      const card = document.createElement('div');
      card.className = 'choice-card';
      card.innerHTML = `
        <div class="card-icon">${c.icon}</div>
        <div class="card-title">${c.title}</div>
        <div class="card-tags">${c.tags.map((t) => `<span class="pill-tag">${t}</span>`).join('')}</div>
        <div class="card-desc">${c.desc}</div>
      `;
      card.onclick = () => {
        c.apply();
        renderHeader();
        showNextDoors();
      };
      grid.appendChild(card);
    });
  }

  function showNextDoors() {
    $('rewardChoicesBlock').style.display = 'none';
    $('doorsBlock').style.display = '';
    const grid = $('doorsGrid');
    grid.innerHTML = '';

    const themeKeys = Object.keys(THEMES);
    const nextStage = state.stage + 1;
    const isBossNext = nextStage % 4 === 0;

    const doors = isBossNext
      ? [{ themeId: themeKeys[(state.chapter) % themeKeys.length], encounter: 'boss', reward: REWARD_TYPES.boss }]
      : [
          { themeId: themeKeys[Math.floor(Math.random() * themeKeys.length)], encounter: 'normal', reward: REWARD_TYPES.weapon },
          { themeId: themeKeys[Math.floor(Math.random() * themeKeys.length)], encounter: 'elite', reward: REWARD_TYPES.elite },
          { themeId: themeKeys[Math.floor(Math.random() * themeKeys.length)], encounter: 'normal', reward: REWARD_TYPES.supply },
        ];

    doors.forEach((d) => {
      const th = THEMES[d.themeId];
      const card = document.createElement('div');
      card.className = 'door-card';
      card.innerHTML = `
        <div class="card-icon">${th.icon} ${d.reward.icon}</div>
        <div class="card-title">${th.name} · ${d.reward.name}</div>
        <div class="card-tags">
          <span class="pill-tag">${d.encounter === 'boss' ? '👹 章末 Boss' : d.encounter === 'elite' ? '👑 精英高压' : '⚔️ 普通遭遇'}</span>
        </div>
        <div class="card-desc">${d.reward.desc}</div>
      `;
      card.onclick = () => {
        state.stage = nextStage;
        if (nextStage > 4) {
          state.chapter++;
          state.stage = 1;
        }
        state.themeId = d.themeId;
        state.encounterType = d.encounter;
        switchPhase('loadout');
        renderAll();
      };
      grid.appendChild(card);
    });
  }

  // ---------------- Canvas 绘制（等距感像素卡通岛群） ----------------
  function drawBattle() {
    const theme = THEMES[state.themeId];
    const W = canvas.width;
    const H = canvas.height;

    ctx.save();
    if (battle.shake > 0) {
      ctx.translate((Math.random() - 0.5) * battle.shake, (Math.random() - 0.5) * battle.shake);
    }

    // 天空渐变
    const sky = ctx.createLinearGradient(0, 0, 0, H);
    sky.addColorStop(0, theme.skyTop);
    sky.addColorStop(1, theme.skyBottom);
    ctx.fillStyle = sky;
    ctx.fillRect(0, 0, W, H);

    // 立体浮岛平台
    theme.platforms.forEach((p) => {
      // 暗面底座
      ctx.fillStyle = theme.islandDark;
      ctx.fillRect(p.x + 6, p.y + 12, p.w, p.h);
      // 侧壁
      ctx.fillStyle = theme.islandSide;
      ctx.fillRect(p.x, p.y + 10, p.w, p.h);
      // 顶面草坪/地台
      ctx.fillStyle = theme.islandTop;
      ctx.fillRect(p.x - 3, p.y, p.w + 6, 14);
      // 像素轮廓描边
      ctx.strokeStyle = '#3a3128';
      ctx.lineWidth = 2.5;
      ctx.strokeRect(p.x, p.y, p.w, p.h);
    });

    // 海面水域（落水即死线）
    ctx.fillStyle = theme.waterColor;
    ctx.fillRect(0, battle.waterY, W, H - battle.waterY);
    ctx.fillStyle = theme.waterHighlight;
    ctx.fillRect(0, battle.waterY, W, 5);

    // 常驻炸药桶
    battle.barrels.forEach((b) => {
      ctx.fillStyle = '#8f3b26';
      ctx.strokeStyle = '#27221d';
      ctx.lineWidth = 2;
      ctx.fillRect(b.x - 10, b.y - 22, 20, 22);
      ctx.strokeRect(b.x - 10, b.y - 22, 20, 22);
      ctx.fillStyle = '#ffd166';
      ctx.fillRect(b.x - 10, b.y - 14, 20, 4);
    });

    // 绘制单位（球头 + 圆台身）
    [...battle.playerUnits, ...battle.enemyUnits].forEach((u) => {
      if (!u.alive) return;
      const isSelected = u.uid === battle.selectedUid && battle.turn === 'player';
      const bodyColor = u.team === 'player' ? '#cf4336' : (u.isBoss ? '#1f3f75' : '#2f6db0');
      const scale = u.isBoss ? 1.3 : 1;

      // 落地影
      ctx.fillStyle = 'rgba(39, 34, 29, 0.25)';
      ctx.beginPath();
      ctx.ellipse(u.x, u.y + 1, 13 * scale, 4 * scale, 0, 0, Math.PI * 2);
      ctx.fill();

      // 圆台身
      ctx.fillStyle = bodyColor;
      ctx.strokeStyle = '#27221d';
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.moveTo(u.x - 7 * scale, u.y - 16 * scale);
      ctx.lineTo(u.x + 7 * scale, u.y - 16 * scale);
      ctx.lineTo(u.x + 11 * scale, u.y);
      ctx.lineTo(u.x - 11 * scale, u.y);
      ctx.closePath();
      ctx.fill();
      ctx.stroke();

      // 球形头
      ctx.beginPath();
      ctx.arc(u.x, u.y - 23 * scale, 8.5 * scale, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();

      // 选中血条（或敌方血条）
      if (isSelected || u.team === 'enemy' || u.hp < u.maxHp) {
        const bw = 32;
        const bh = 5;
        const bx = u.x - bw / 2;
        const by = u.y - 39 * scale;
        ctx.fillStyle = '#27221d';
        ctx.fillRect(bx - 1, by - 1, bw + 2, bh + 2);
        ctx.fillStyle = '#5c5247';
        ctx.fillRect(bx, by, bw, bh);
        ctx.fillStyle = u.team === 'player' ? '#e35546' : '#4a8fe0';
        ctx.fillRect(bx, by, bw * Math.max(0, u.hp / u.maxHp), bh);
      }

      // 序号标签
      ctx.fillStyle = '#27221d';
      ctx.font = 'bold 11px sans-serif';
      ctx.textAlign = 'center';
      ctx.fillText(u.name, u.x, u.y - 44 * scale);
    });

    // 瞄准预测线（轨迹预测 / 任意选点准星 / 放置圈）
    if (battle.turn === 'player' && battle.mouse.inside) {
      const u = getSelectedUnit();
      if (u) {
        if (battle.actionMode === 'jump' && !battle.hasJumped) {
          const vel = computeThrowVelocity(u.x, u.y - 16, battle.mouse.x, battle.mouse.y, 380);
          drawTrajectoryPreview(u.x, u.y - 16, vel.vx, vel.vy, 680, '#2f6db0');
        } else if (battle.actionMode === 'weapon') {
          const wf = state.frames.find((f) => f.fid === battle.selectedFrameId);
          if (wf) {
            const rw = resolveWeaponForUnit(wf, u.slotIdx);
            if (rw.mode === MODES.THROW) {
              const vel = computeThrowVelocity(u.x, u.y - 20, battle.mouse.x, battle.mouse.y, rw.maxSpeed || 540);
              drawTrajectoryPreview(u.x, u.y - 22, vel.vx, vel.vy, rw.gravity || 560, rw.color);
            } else if (rw.mode === MODES.POINT) {
              ctx.strokeStyle = '#cf4336';
              ctx.lineWidth = 2;
              ctx.setLineDash([5, 4]);
              ctx.beginPath();
              ctx.moveTo(battle.mouse.x, 0);
              ctx.lineTo(battle.mouse.x, battle.mouse.y);
              ctx.stroke();
              ctx.setLineDash([]);
              ctx.beginPath();
              ctx.arc(battle.mouse.x, battle.mouse.y, 14, 0, Math.PI * 2);
              ctx.stroke();
            } else if (rw.mode === MODES.PLACE) {
              ctx.strokeStyle = '#8f3b26';
              ctx.lineWidth = 2;
              ctx.setLineDash([6, 4]);
              ctx.beginPath();
              ctx.arc(u.x, u.y - 12, rw.placeRange || 170, 0, Math.PI * 2);
              ctx.stroke();
              ctx.setLineDash([]);
            }
          }
        }
      }
    }

    // 弹体
    battle.projectiles.forEach((pr) => {
      ctx.fillStyle = pr.weapon.color;
      ctx.strokeStyle = '#27221d';
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.arc(pr.x, pr.y, pr.weapon.isBoulder ? 10 : 6.5, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();
    });

    // 特效
    battle.effects.forEach((ef) => {
      const p = ef.t / ef.dur;
      if (ef.type === 'ring' || ef.type === 'splash' || ef.type === 'fire') {
        ctx.save();
        ctx.globalAlpha = 1 - p;
        ctx.fillStyle = ef.color;
        ctx.beginPath();
        ctx.arc(ef.x, ef.y, ef.radius * (0.35 + 0.65 * p), 0, Math.PI * 2);
        ctx.fill();
        ctx.restore();
      } else if (ef.type === 'arc') {
        ctx.strokeStyle = ef.color;
        ctx.lineWidth = 3;
        ctx.beginPath();
        ctx.moveTo(ef.x, ef.y);
        ctx.lineTo((ef.x + ef.tx) / 2, (ef.y + ef.ty) / 2 - 18);
        ctx.lineTo(ef.tx, ef.ty);
        ctx.stroke();
      } else if (ef.type === 'text') {
        ctx.save();
        ctx.globalAlpha = 1 - p;
        ctx.fillStyle = ef.color;
        ctx.font = '900 13px sans-serif';
        ctx.textAlign = 'center';
        ctx.fillText(ef.text, ef.x, ef.y - p * 26);
        ctx.restore();
      }
    });

    ctx.restore();
  }

  function drawTrajectoryPreview(sx, sy, vx, vy, g, color) {
    ctx.fillStyle = color;
    let x = sx;
    let y = sy;
    let curVy = vy;
    const step = 0.04;
    for (let i = 0; i < 28; i++) {
      const prevY = y;
      curVy += g * step;
      x += vx * step;
      y += curVy * step;
      ctx.beginPath();
      ctx.arc(x, y, 3, 0, Math.PI * 2);
      ctx.fill();
      if (findPlatformSurface(x, prevY, y) || y >= battle.waterY) break;
    }
  }

  // ---------------- 顶部与测试快捷按钮事件 ----------------
  $('btnTogglePhase').onclick = () => {
    if (state.phase === 'loadout') enterBattle();
    else {
      switchPhase('loadout');
      renderAll();
    }
  };
  $('btnBackLoadout').onclick = () => {
    switchPhase('loadout');
    renderAll();
  };
  $('btnResetRun').onclick = () => startNewRun();
  $('btnCodex').onclick = () => openCodexModal();
  $('btnCloseModal').onclick = () => closeModal();
  $('modalOverlay').onclick = (e) => {
    if (e.target === $('modalOverlay')) closeModal();
  };

  $('btnModeJump').onclick = () => {
    if (battle.turn !== 'player' || battle.hasJumped) return;
    battle.actionMode = battle.actionMode === 'jump' ? 'weapon' : 'jump';
    renderBattleHud();
  };
  $('btnEndTurn').onclick = () => {
    if (battle.turn !== 'player') return;
    runEnemyTurn();
  };

  // 方便快速体验编成边界的测试按钮
  $('btnDemoAddUnit').onclick = () => {
    if (state.units.length >= 7) {
      showToast('原型横排上限 7 名棋子');
      return;
    }
    state.units.push({ uid: state.nextUid++, name: `${state.nextUid - 1}号`, maxHp: 100 });
    renderLoadout();
  };

  $('btnDemoAddFrame').onclick = () => {
    const pool = FRAME_TEMPLATES.filter((t) => t.tplId !== 'f_cherry_team');
    const pick = pool[Math.floor(Math.random() * pool.length)];
    state.frames.push(createFrameFromTemplate(pick, Math.floor(Math.random() * state.units.length)));
    renderLoadout();
  };

  $('btnDemoDrainRevive').onclick = () => {
    state.reviveLeft = 0;
    renderHeader();
  };

  // 启动
  startNewRun();
})();
