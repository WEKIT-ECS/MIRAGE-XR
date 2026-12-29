using System.Reflection;
using MirageXR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Tests
{
    public class MainScreenSpatialViewTests
    {
        private static void SetScrollRect(MainScreenSpatialView view, ScrollRect scrollRect)
        {
            var field = typeof(MainScreenSpatialView).GetField(
                "_scrollRect",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, "Expected private field _scrollRect on MainScreenSpatialView.");
            field.SetValue(view, scrollRect);
        }

        [Test]
        public void ActivityListScrollToTopSmooth_WhenViewInactive_SnapsToTopWithoutStartingCoroutine()
        {
            var root = new GameObject("MainScreenView");
            try
            {
                var view = root.AddComponent<MainScreenSpatialView>();

                var scrollGo = new GameObject("ScrollRect", typeof(RectTransform), typeof(ScrollRect));
                scrollGo.transform.SetParent(root.transform, false);
                var scrollRect = scrollGo.GetComponent<ScrollRect>();

                var viewportGo = new GameObject("Viewport", typeof(RectTransform));
                viewportGo.transform.SetParent(scrollGo.transform, false);
                var viewportRt = viewportGo.GetComponent<RectTransform>();
                viewportRt.sizeDelta = new Vector2(100f, 100f);

                var contentGo = new GameObject("Content", typeof(RectTransform));
                contentGo.transform.SetParent(viewportGo.transform, false);
                var contentRt = contentGo.GetComponent<RectTransform>();
                contentRt.sizeDelta = new Vector2(100f, 500f);

                scrollRect.viewport = viewportRt;
                scrollRect.content = contentRt;
                scrollRect.vertical = true;
                scrollRect.horizontal = false;
                scrollRect.verticalNormalizedPosition = 0.25f;

                SetScrollRect(view, scrollRect);

                root.SetActive(false);
                Assert.IsFalse(view.gameObject.activeInHierarchy);

                Assert.DoesNotThrow(() => view.ActivityListScrollToTopSmooth(0.3f));
                LogAssert.NoUnexpectedReceived();
                Assert.AreEqual(1f, scrollRect.verticalNormalizedPosition, 0.001f);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ActivityListScrollToTopSmooth_WhenScrollRectNull_DoesNotThrow()
        {
            var root = new GameObject("MainScreenView");
            try
            {
                var view = root.AddComponent<MainScreenSpatialView>();
                SetScrollRect(view, null);

                Assert.DoesNotThrow(() => view.ActivityListScrollToTopSmooth(0.3f));
                root.SetActive(false);
                Assert.DoesNotThrow(() => view.ActivityListScrollToTopSmooth(0.3f));
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
