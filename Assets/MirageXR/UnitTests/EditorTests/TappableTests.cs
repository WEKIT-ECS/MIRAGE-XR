using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Tests
{
    public class TappableTests
    {
        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        private GameObject CreateObject(string name)
        {
            var go = new GameObject(name);
            _createdObjects.Add(go);
            return go;
        }

        [Test]
        public void Tap_OnPointerEnter_Test()
        {
            var obj = CreateObject("TappableTest_Enter");
            var tappable = obj.AddComponent<Tappable>();

            tappable.OnPointerEnter(null);

            Assert.IsTrue(tappable.IsSelected);
        }

        [Test]
        public void Tap_OnPointerExit_Test()
        {
            var obj = CreateObject("TappableTest_Exit");
            var tappable = obj.AddComponent<Tappable>();

            tappable.OnPointerExit(null);

            Assert.IsFalse(tappable.IsSelected);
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
