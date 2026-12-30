using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Undergrid.Tests
{
    /// <summary>Проверяет данные, которые оболочка астероида передаёт видеокарте.</summary>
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

        [Test]
        public void MeshReadsVertexFieldsInTheirOrder()
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
            var job = Type.GetType("Undergrid.Expedition.HexMeshJob, Assembly-CSharp", true);
            var type = job.GetNestedType("Vertex", members);
            var layout = (VertexAttributeDescriptor[])job.GetField("VertexLayout", members).GetValue(null);
            var expected = new Dictionary<string, object>
            {
                ["Position"] = new Vector3(1, 2, 3), ["Tint"] = new Color32(4, 5, 6, 7), ["Data"] = new Vector4(8, 9, 10, 11),
                ["Center"] = new Vector2(12, 13), ["Local"] = new Vector2(14, 15)
            };
            object vertex = Activator.CreateInstance(type);
            foreach (var field in expected) type.GetField(field.Key, members).SetValue(vertex, field.Value);
            var vertices = Array.CreateInstance(type, 2);
            vertices.SetValue(vertex, 1);

            var mesh = new Mesh();
            try
            {
                mesh.SetVertexBufferParams(vertices.Length, layout);
                typeof(Mesh).GetMethods().Single(method => method.Name == nameof(Mesh.SetVertexBufferData) &&
                        method.GetParameters()[0].ParameterType.IsArray).MakeGenericMethod(type)
                    .Invoke(mesh, new object[] { vertices, 0, 0, vertices.Length, 0, MeshUpdateFlags.Default });

                var data = new List<Vector4>();
                var centers = new List<Vector2>();
                var locals = new List<Vector2>();
                mesh.GetUVs(0, data);
                mesh.GetUVs(1, centers);
                mesh.GetUVs(2, locals);
                Assert.AreEqual(expected["Position"], mesh.vertices[1]);
                Assert.AreEqual(expected["Tint"], mesh.colors32[1]);
                Assert.AreEqual(expected["Data"], data[1]);
                Assert.AreEqual(expected["Center"], centers[1]);
                Assert.AreEqual(expected["Local"], locals[1]);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
    }
}
