using System;
using MirageXR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Tests
{
    public class ManipulationControllerCopyTests
    {
        private const string XRGrabInteractableTypeName =
            "UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable, Unity.XR.Interaction.Toolkit";
        private const string XRGeneralGrabTransformerTypeName =
            "UnityEngine.XR.Interaction.Toolkit.Transformers.XRGeneralGrabTransformer, Unity.XR.Interaction.Toolkit";

        [Test]
        public void StripPhysicsAndInteractionComponents_TaskStationHierarchy_RemovesInteractablesAndRigidbodyWithoutErrors()
        {
            var grabType = Type.GetType(XRGrabInteractableTypeName);
            var transformerType = Type.GetType(XRGeneralGrabTransformerTypeName);
            Assert.NotNull(grabType, "Expected XRGrabInteractable type to be loaded.");
            Assert.NotNull(transformerType, "Expected XRGeneralGrabTransformer type to be loaded.");

            var go = new GameObject("CopyObject_TaskStation");
            try
            {
                go.AddComponent<MeshFilter>();
                go.AddComponent<MeshRenderer>();
                go.AddComponent<BoxCollider>();
                var rb = go.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;
                go.AddComponent(transformerType);
                go.AddComponent(grabType);

                ManipulationController.StripPhysicsAndInteractionComponents(go);

                LogAssert.NoUnexpectedReceived();
                Assert.IsNull(go.GetComponent(grabType), "XRGrabInteractable should be removed from CopyObject.");
                Assert.IsNull(go.GetComponent(transformerType), "XRGeneralGrabTransformer should be removed from CopyObject.");
                Assert.IsNull(go.GetComponent<Rigidbody>(), "Rigidbody should be removed from CopyObject.");
                Assert.IsNull(go.GetComponent<Collider>(), "Collider should be removed from CopyObject.");
                Assert.IsNotNull(go.GetComponent<MeshRenderer>(), "MeshRenderer should remain for ghost rendering.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void StripPhysicsAndInteractionComponents_AugmentationNestedHierarchy_RemovesDependentScriptsJointsAndPhysicsWithoutErrors()
        {
            var grabType = Type.GetType(XRGrabInteractableTypeName);
            var transformerType = Type.GetType(XRGeneralGrabTransformerTypeName);
            Assert.NotNull(grabType, "Expected XRGrabInteractable type to be loaded.");
            Assert.NotNull(transformerType, "Expected XRGeneralGrabTransformer type to be loaded.");

            var root = new GameObject("CopyObject_Augmentation");
            try
            {
                root.AddComponent<MeshFilter>();
                root.AddComponent<MeshRenderer>();
                root.AddComponent<BoxCollider>();
                var rootRb = root.AddComponent<Rigidbody>();
                rootRb.isKinematic = true;
                rootRb.useGravity = false;
                root.AddComponent(transformerType);
                root.AddComponent(grabType);

                var fakeFloorChild = new GameObject("FakeFloorChild");
                fakeFloorChild.transform.SetParent(root.transform, false);
                fakeFloorChild.AddComponent<FakeFloor>();

                var jointChild = new GameObject("JointChild");
                jointChild.transform.SetParent(root.transform, false);
                var childRb = jointChild.AddComponent<Rigidbody>();
                childRb.isKinematic = true;
                childRb.useGravity = false;
                jointChild.AddComponent<FixedJoint>();
                jointChild.AddComponent(grabType);

                var meshChild = new GameObject("MeshChild");
                meshChild.transform.SetParent(root.transform, false);
                meshChild.AddComponent<MeshFilter>();
                meshChild.AddComponent<MeshRenderer>();

                ManipulationController.StripPhysicsAndInteractionComponents(root);

                LogAssert.NoUnexpectedReceived();
                Assert.AreEqual(0, root.GetComponentsInChildren(grabType, true).Length, "All XRGrabInteractables should be removed.");
                Assert.AreEqual(0, root.GetComponentsInChildren(transformerType, true).Length, "All XRGeneralGrabTransformers should be removed.");
                Assert.AreEqual(0, root.GetComponentsInChildren<FakeFloor>(true).Length, "Dependent FakeFloor should be removed before Collider.");
                Assert.AreEqual(0, root.GetComponentsInChildren<Joint>(true).Length, "All Joints should be removed before Rigidbody.");
                Assert.AreEqual(0, root.GetComponentsInChildren<Rigidbody>(true).Length, "All Rigidbodies should be removed.");
                Assert.AreEqual(0, root.GetComponentsInChildren<Collider>(true).Length, "All Colliders should be removed.");
                Assert.AreEqual(2, root.GetComponentsInChildren<MeshRenderer>(true).Length, "MeshRenderers should remain for ghost rendering.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
