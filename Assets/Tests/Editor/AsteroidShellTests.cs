using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Undergrid.Tests
{
    /// <summary>Проверяет, что шейдер оболочки астероида остаётся совместим с SRP Batcher.</summary>
    public sealed class AsteroidShellTests
    {
        [Test]
        public void ShellShaderWorksWithSrpBatcher()
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Scripts/Expedition/AsteroidShell.shader");
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader));

            // Открытого способа узнать совместимость нет, эти же методы использует Inspector шейдера.
            const BindingFlags hidden = BindingFlags.Static | BindingFlags.NonPublic;
            var code = typeof(ShaderUtil).GetMethod("GetSRPBatcherCompatibilityCode", hidden);
            var reason = typeof(ShaderUtil).GetMethod("GetSRPBatcherCompatibilityIssueReason", hidden);
            int issue = (int)code.Invoke(null, new object[] { shader, 0 });
            Assert.AreEqual(0, issue, issue == 0 ? "" : (string)reason.Invoke(null, new object[] { shader, 0, issue }));
        }
    }
}
