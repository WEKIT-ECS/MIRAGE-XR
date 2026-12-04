using MirageXR;
using NUnit.Framework;
using UnityEngine;

namespace MirageXR.UnitTests.EditorTests
{
    public class TaskStationLocatorTests
    {
        private GameObject _cameraGo;
        private Camera _camera;

        [SetUp]
        public void SetUp()
        {
            _cameraGo = new GameObject("TestCamera");
            _cameraGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _camera = _cameraGo.AddComponent<Camera>();
            _camera.fieldOfView = 60f;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 100f;
            _camera.aspect = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            if (_cameraGo != null)
            {
                Object.DestroyImmediate(_cameraGo);
            }
        }

        [Test]
        public void TryCalculateArrowPose_ReturnsFalse_WhenCameraIsNull()
        {
            var visible = TaskStationLocator.TryCalculateArrowPose(null, Vector3.right * 5f, 1f, out _, out _);
            Assert.IsFalse(visible);
        }

        [Test]
        public void TryCalculateArrowPose_ReturnsFalse_WhenTargetInFrontAndInViewport()
        {
            var visible = TaskStationLocator.TryCalculateArrowPose(_camera, new Vector3(0f, 0f, 3f), 1f, out _, out _);
            Assert.IsFalse(visible);
        }

        [Test]
        public void TryCalculateArrowPose_PointsRight_WhenTargetOffscreenRight()
        {
            var visible = TaskStationLocator.TryCalculateArrowPose(_camera, new Vector3(5f, 0f, 1f), 1f, out var pos, out var rot);
            Assert.IsTrue(visible);
            Assert.AreEqual(new Vector3(0f, 0f, 1f), pos);
            var arrowRadialDir = rot * Vector3.up;
            Assert.Greater(arrowRadialDir.x, 0.99f);
            Assert.Less(Mathf.Abs(arrowRadialDir.y), 0.01f);
        }

        [Test]
        public void TryCalculateArrowPose_PointsLeft_WhenTargetOffscreenLeft()
        {
            var visible = TaskStationLocator.TryCalculateArrowPose(_camera, new Vector3(-5f, 0f, 1f), 1f, out _, out var rot);
            Assert.IsTrue(visible);
            var arrowRadialDir = rot * Vector3.up;
            Assert.Less(arrowRadialDir.x, -0.99f);
            Assert.Less(Mathf.Abs(arrowRadialDir.y), 0.01f);
        }

        [Test]
        public void TryCalculateArrowPose_PointsUp_WhenTargetOffscreenAbove()
        {
            var visible = TaskStationLocator.TryCalculateArrowPose(_camera, new Vector3(0f, 5f, 1f), 1f, out _, out var rot);
            Assert.IsTrue(visible);
            var arrowRadialDir = rot * Vector3.up;
            Assert.Greater(arrowRadialDir.y, 0.99f);
            Assert.Less(Mathf.Abs(arrowRadialDir.x), 0.01f);
        }

        [Test]
        public void TryCalculateArrowPose_RemainsVisibleAndPointsSideways_WhenTargetBehindCamera()
        {
            var visibleRightBehind = TaskStationLocator.TryCalculateArrowPose(_camera, new Vector3(2f, 0f, -3f), 1f, out _, out var rotRight);
            Assert.IsTrue(visibleRightBehind);
            Assert.Greater((rotRight * Vector3.up).x, 0.99f);

            var visibleDirectBehind = TaskStationLocator.TryCalculateArrowPose(_camera, new Vector3(0f, 0f, -3f), 1f, out _, out var rotDirect);
            Assert.IsTrue(visibleDirectBehind);
            Assert.Greater((rotDirect * Vector3.up).x, 0.99f);
        }
    }
}
