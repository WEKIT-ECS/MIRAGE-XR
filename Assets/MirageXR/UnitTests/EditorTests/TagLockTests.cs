using System.Collections.Generic;
using MirageXR;
using NUnit.Framework;
using UnityEngine;

namespace Tests
{
    public class TagLockTests
    {
        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        private GameObject CreateObject(string name)
        {
            var go = new GameObject(name);
            _createdObjects.Add(go);
            return go;
        }

        [Test]
        public void Tag_LockPosition_Test()
        {
            var obj = CreateObject("TagLockTest_Lock");
            var tagLock = obj.AddComponent<TagLock>();
            var radialView = obj.AddComponent<RadialView>();

            tagLock.LockPosition();

            Assert.IsFalse(radialView.enabled);
        }

        [Test]
        public void Tag_ReleasePosition_Test()
        {
            var obj = CreateObject("TagLockTest_Release");
            var tagLock = obj.AddComponent<TagLock>();
            var radialView = obj.AddComponent<RadialView>();

            tagLock.LockPosition();
            tagLock.ReleasePosition();

            Assert.IsTrue(radialView.enabled);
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
