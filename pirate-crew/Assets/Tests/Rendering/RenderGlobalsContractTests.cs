using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PirateCrew.Rendering;
using PirateCrew.Rendering.Pixelart;
using UnityEngine;

namespace PirateCrew.Tests
{
    /// <summary>
    /// 渲染名字契约（<see cref="RenderGlobals"/>）的**守护测试**：C# 侧拼错或 shader 侧改名
    /// 都必须当场红，而不是在运行时静默失效（读不到全局 → 退回常量；材质设到不存在的属性 →
    /// 无声丢弃，两边都不报错）。
    ///
    /// 【两条断言】
    /// <list type="number">
    ///   <item><b>源码出现</b>：<see cref="RenderGlobals"/>（含 <see cref="RenderGlobals.MaterialProps"/>）
    ///         的每个 shader 标识符常量，都要在 <c>Assets/Resources/PixelartShaders/</c> 下的
    ///         <c>.shader</c>/<c>.hlsl</c> 源文件里以完整标识符出现（<c>\b</c> 边界）；
    ///         资产路径与渲染器资产名不是 shader 源码里的名字，不参与本断言。</item>
    ///   <item><b>属性已声明</b>：<see cref="RenderGlobals.MaterialProps"/> 的每一项都要在
    ///         <see cref="RenderGlobals.ToonLitShaderName"/> 的 Properties 块里
    ///         （<see cref="Shader.HasProperty"/> 为真）。</item>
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
        /// <c>PirateCrew/</c> 或 <c>Hidden/PirateCrew/</c> 开头。其余（渲染器资产目录、渲染器资产名）
        /// 是资产侧契约，不在 shader 源码里。
        /// </summary>
        static bool IsShaderIdentifier(string value)
        {
            return value.StartsWith("_", StringComparison.Ordinal)
                || value.StartsWith("PirateCrew/", StringComparison.Ordinal)
                || value.StartsWith("Hidden/PirateCrew/", StringComparison.Ordinal);
        }
    }
}
