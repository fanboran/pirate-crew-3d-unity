using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 渲染名字契约（<see cref="RenderGlobals"/>）的**守护测试**：C# 侧拼错或 shader 侧改名
    /// 都必须当场红，而不是在运行时静默失效（读不到全局 → 退回常量；材质设到不存在的属性 →
    /// 无声丢弃，两边都不报错）。
    ///
    /// 【四条断言】
    /// <list type="number">
    ///   <item><b>源码出现</b>：<see cref="RenderGlobals"/>（含 <see cref="RenderGlobals.MaterialProps"/>）
    ///         的每个 shader 标识符常量，都要在 <c>Assets/Resources/PixelartShaders/</c> 下的
    ///         <c>.shader</c>/<c>.hlsl</c> 源文件里以完整标识符出现（<c>\b</c> 边界）；
    ///         资产路径与渲染器资产名不是 shader 源码里的名字，不参与本断言。</item>
    ///   <item><b>属性已声明</b>：<see cref="RenderGlobals.MaterialProps"/> 的每一项都要在
    ///         <see cref="RenderGlobals.ToonLitShaderName"/> 的 Properties 块里
    ///         （<see cref="Shader.HasProperty"/> 为真）。</item>
    ///   <item><b>登记完整</b>：PostLineToonLit 的 Properties 块里声明的每个属性都要在
    ///         <see cref="RenderGlobals.MaterialProps"/> 登记（防止 shader 新增属性后登记表漏项）。</item>
    ///   <item><b>字面量不外泄</b>：运行时 C#（<c>Assets/Scripts</c>）里不得出现这些属性名的
    ///         字符串字面量——唯一允许出现的地方是 <see cref="RenderGlobals"/> 自身。</item>
    /// </list>
    ///
    /// 【无头 harness】只能跑在 Unity 里（要 Application.dataPath 与 Shader），无头 harness
    /// 环境按既有惯例跳过——写法照 <c>Assets/Tests/Battle/PixelartSceneContractTests.cs</c>。
    /// </summary>
    public class RenderGlobalsContractTests
    {
        [Test]
        public void ShaderIdentifierConstants_AppearInShaderSources()
        {
            try
            {
                RunShaderSourceCheck();
            }
            catch (System.Security.SecurityException)
            {
                // 无头 harness 环境走不到 Unity 原生 API（Application.dataPath 等原生 ECall
                // 必抛 SecurityException，AGENTS 调试规范的已知边界）——本测试只在 Unity
                // EditMode 下有意义。守卫包住整个检查体（同 PixelartSceneContractTests 写法）。
                Assert.Ignore("无头 harness 环境调不到 Unity 原生 API——跳过（Unity EditMode 下照常执行）。");
            }
        }

        [Test]
        public void MaterialProps_AreDeclaredOnToonLitShader()
        {
            try
            {
                RunMaterialPropsCheck();
            }
            catch (System.Security.SecurityException)
            {
                Assert.Ignore("无头 harness 环境调不到 Unity 原生 API——跳过（Unity EditMode 下照常执行）。");
            }
        }

        [Test]
        public void MaterialProps_CoverEveryToonLitProperty()
        {
            try
            {
                RunMaterialPropsCoverageCheck();
            }
            catch (System.Security.SecurityException)
            {
                Assert.Ignore("无头 harness 环境调不到 Unity 原生 API——跳过（Unity EditMode 下照常执行）。");
            }
        }

        [Test]
        public void ToonLitPropertyLiterals_OnlyInRenderGlobals()
        {
            try
            {
                RunPropertyLiteralCheck();
            }
            catch (System.Security.SecurityException)
            {
                Assert.Ignore("无头 harness 环境调不到 Unity 原生 API——跳过（Unity EditMode 下照常执行）。");
            }
        }

        static void RunShaderSourceCheck()
        {
            string shaderDir = Path.Combine(Application.dataPath, "Resources", "PixelartShaders");
            if (!Directory.Exists(shaderDir))
            {
                Assert.Ignore("PixelartShaders 目录不存在——跳过名字契约检查。");
                return;
            }

            var sources = new List<string>();
            foreach (string file in Directory.GetFiles(shaderDir, "*", SearchOption.TopDirectoryOnly))
            {
                if (file.EndsWith(".shader", StringComparison.Ordinal)
                    || file.EndsWith(".hlsl", StringComparison.Ordinal))
                    sources.Add(File.ReadAllText(file));
            }

            Assert.That(sources, Is.Not.Empty, "PixelartShaders 下没有任何 .shader/.hlsl 源文件");

            var missing = new List<string>();
            int checkedCount = 0;
            foreach (FieldInfo field in StringConstants(typeof(RenderGlobals)))
            {
                string value = (string)field.GetRawConstantValue();
                // 资产路径 / 渲染器资产名不是 shader 源码里的标识符：没有"在 shader 里出现"这条契约。
                if (!IsShaderIdentifier(value))
                    continue;

                checkedCount++;
                string pattern = @"\b" + Regex.Escape(value) + @"\b";
                if (!sources.Exists(source => Regex.IsMatch(source, pattern)))
                    missing.Add(field.DeclaringType.Name + "." + field.Name + " = \"" + value + "\"");
            }

            Assert.That(checkedCount, Is.GreaterThan(0), "没有取到任何 shader 标识符常量（反射口径变了？）");
            Assert.That(missing, Is.Empty,
                "以下名字常量在 PixelartShaders 的 .shader/.hlsl 源文件里找不到（C# 拼错或 shader 改名）：\n"
                + string.Join("\n", missing));
        }

        static void RunMaterialPropsCheck()
        {
            Shader shader = PixelartShaders.Load(RenderGlobals.ToonLitShaderName);
            Assert.That(shader, Is.Not.Null,
                "PostLineToonLit 取不到（Resources 摆放或编译问题）——材质属性名契约无从验证。");

            // Shader 本身没有 HasProperty（那是 Material 的 API）：建一个临时材质读 shader 的属性表。
            var probe = new Material(shader);
            try
            {
                var missing = new List<string>();
                foreach (FieldInfo field in StringConstants(typeof(RenderGlobals.MaterialProps)))
                {
                    string value = (string)field.GetRawConstantValue();
                    if (!probe.HasProperty(value))
                        missing.Add(field.Name + " = \"" + value + "\"");
                }

                Assert.That(missing, Is.Empty,
                    "以下材质属性在 PostLineToonLit 的 Properties 块里不存在（C# 拼错或 shader 改名）：\n"
                    + string.Join("\n", missing));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(probe);
            }
        }

        /// <summary>
        /// PostLineToonLit 的 Properties 块 → 登记表：shader 声明的每个属性名都必须能在
        /// <see cref="RenderGlobals.MaterialProps"/> 找到（防"shader 加了属性、登记表漏了"）。
        /// </summary>
        static void RunMaterialPropsCoverageCheck()
        {
            string shaderPath = Path.Combine(Application.dataPath,
                "Resources", "PixelartShaders", "PostLineToonLit.shader");
            Assert.That(File.Exists(shaderPath), Is.True, "PostLineToonLit.shader 不存在：" + shaderPath);

            var declared = new List<string>();
            bool inProperties = false;
            foreach (string line in File.ReadAllLines(shaderPath))
            {
                string trimmed = line.Trim();
                if (!inProperties)
                {
                    if (trimmed == "Properties")
                        inProperties = true;
                    continue;
                }

                if (trimmed.StartsWith("}", StringComparison.Ordinal))
                    break;
                if (trimmed.StartsWith("//", StringComparison.Ordinal))
                    continue;

                Match match = Regex.Match(trimmed, @"^(?:\[[^\]]*\]\s*)*(_[A-Za-z0-9_]+)\s*\(");
                if (match.Success)
                    declared.Add(match.Groups[1].Value);
            }

            Assert.That(declared, Is.Not.Empty, "没能从 Properties 块解析出属性名（shader 结构变了？）");

            var registered = new HashSet<string>();
            foreach (FieldInfo field in StringConstants(typeof(RenderGlobals.MaterialProps)))
                registered.Add((string)field.GetRawConstantValue());

            var missing = new List<string>();
            foreach (string name in declared)
            {
                if (!registered.Contains(name))
                    missing.Add(name);
            }

            Assert.That(missing, Is.Empty,
                "PostLineToonLit 的这些属性没有在 RenderGlobals.MaterialProps 登记（shader 加属性后同步登记）：\n"
                + string.Join("\n", missing));
        }

        /// <summary>
        /// 运行时 C# 的字符串字面量反向检查：ToonLit 属性名只能出现在 <see cref="RenderGlobals"/>
        /// 自身（其余位置必须引 <see cref="RenderGlobals.MaterialProps"/> 常量）。
        /// 扫描范围是运行时程序集 <c>Assets/Scripts</c>。
        /// </summary>
        static void RunPropertyLiteralCheck()
        {
            string scriptsDir = Path.Combine(Application.dataPath, "Scripts");
            Assert.That(Directory.Exists(scriptsDir), Is.True, "Scripts 目录不存在：" + scriptsDir);

            var names = new List<string>();
            foreach (FieldInfo field in StringConstants(typeof(RenderGlobals.MaterialProps)))
                names.Add((string)field.GetRawConstantValue());

            var offenders = new List<string>();
            foreach (string file in Directory.GetFiles(scriptsDir, "*.cs", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(file) == "RenderGlobals.cs")
                    continue;

                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    foreach (string name in names)
                    {
                        if (lines[i].IndexOf("\"" + name + "\"", StringComparison.Ordinal) >= 0)
                            offenders.Add(file.Substring(scriptsDir.Length + 1) + ":" + (i + 1) + "  " + name);
                    }
                }
            }

            Assert.That(offenders, Is.Empty,
                "以下位置仍以字符串字面量写 ToonLit 属性名——改引 RenderGlobals.MaterialProps：\n"
                + string.Join("\n", offenders));
        }

        /// <summary>
        /// 公开的 <c>const string</c> 字段（<c>MaterialProps</c> 由调用方显式按类型传入——
        /// 嵌套类型不会被 <see cref="Type.GetFields()"/> 递归展开）。
        /// </summary>
        static IEnumerable<FieldInfo> StringConstants(Type type)
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (field.IsLiteral && !field.IsInitOnly && field.FieldType == typeof(string))
                    yield return field;
            }
        }

        /// <summary>
        /// 是否为 shader 源码里的标识符：全局 / 属性名以 <c>_</c> 开头，shader 内部名以
        /// <c>CheckersBrawl/</c> 或 <c>Hidden/CheckersBrawl/</c> 开头。其余（渲染器资产目录、渲染器资产名）
        /// 是资产侧契约，不在 shader 源码里。
        /// </summary>
        static bool IsShaderIdentifier(string value)
        {
            return value.StartsWith("_", StringComparison.Ordinal)
                || value.StartsWith("CheckersBrawl/", StringComparison.Ordinal)
                || value.StartsWith("Hidden/CheckersBrawl/", StringComparison.Ordinal);
        }
    }
}
