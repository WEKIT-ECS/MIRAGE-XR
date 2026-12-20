using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI.Extensions;

namespace Tests
{
    public class UIPolygonTests
    {
        private sealed class TestableUIPolygon : UIPolygon
        {
            public UIVertex[] CallSetVbo(Vector2[] vertices, Vector2[] uvs) => SetVbo(vertices, uvs);
        }

        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        private GameObject CreateObject(string name)
        {
            var go = new GameObject(name);
            _createdObjects.Add(go);
            return go;
        }

        [Test]
        public void mainTexture_IsNotNull_Test()
        {
            var obj = CreateObject("UIPolygonTest_MainTexture");
            var polygon = obj.AddComponent<UIPolygon>();

            Assert.IsNotNull(polygon.mainTexture);
        }

        [Test]
        public void DrawPolygon_Test()
        {
            var obj = CreateObject("UIPolygonTest_Draw");
            var polygon = obj.AddComponent<UIPolygon>();

            polygon.DrawPolygon(6);
            Assert.AreEqual(7, polygon.VerticesDistances.Length);
            Assert.AreEqual(new float[] { 1.0f, 1.0f, 1.0f, 1.0f, 1.0f, 1.0f, 0.0f }, polygon.VerticesDistances);
        }

        [Test]
        public void SetVbo_Test()
        {
            var obj = CreateObject("UIPolygonTest_SetVbo");
            var polygon = obj.AddComponent<TestableUIPolygon>();

            Vector2[] vec = { new Vector2(1, 2), new Vector2(1, 3) };
            Vector2[] uvs = { new Vector2(3, 3), new Vector2(1, 2) };

            var vert = UIVertex.simpleVert;
            vert.color = Color.white;
            vert.position = new Vector2(1, 2);
            vert.uv0 = new Vector2(3, 3);
            Assert.AreEqual(vert, polygon.CallSetVbo(vec, uvs)[0]);
        }

        [TearDown]
        public void AfterTest()
        {
            foreach (var go in _createdObjects)
            {
                if (go != null)
                {
                    Object.DestroyImmediate(go);
                }
            }
            _createdObjects.Clear();
        }
    }
}
