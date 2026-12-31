using System;
using System.Collections.Generic;
using System.Linq;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using MirageXR.View;
using NUnit.Framework;
using UnityEngine;

namespace Tests
{
    public class InteractivityControllerTests
    {
        private readonly List<GameObject> _createdObjects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _createdObjects)
            {
                if (go != null)
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }
            _createdObjects.Clear();
        }

        private T CreateComponent<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            _createdObjects.Add(go);
            return go.AddComponent<T>();
        }

        [Test]
        public void PlacementTargetController_EvaluatePlacement_ChecksPositionAndOrientation()
        {
            var target = new PlacementTargetData
            {
                Enabled = true,
                TargetLocation = new LearningExperienceEngine.DataModel.Location
                {
                    Position = new Vector3(1f, 2f, 3f),
                    Rotation = new Vector3(0f, 90f, 0f),
                    Scale = Vector3.one
                },
                PositionToleranceMeters = 0.10f,
                OrientationToleranceDegrees = 15f
            };

            var ok = PlacementTargetController.EvaluatePlacement(
                new Vector3(1.05f, 2.0f, 3.0f),
                Quaternion.Euler(0f, 98f, 0f),
                target);
            Assert.IsTrue(ok.IsCorrect);
            Assert.LessOrEqual(ok.PositionErrorMeters, 0.10f);
            Assert.LessOrEqual(ok.OrientationErrorDegrees, 15f);

            var badPos = PlacementTargetController.EvaluatePlacement(
                new Vector3(1.50f, 2.0f, 3.0f),
                Quaternion.Euler(0f, 90f, 0f),
                target);
            Assert.IsFalse(badPos.IsCorrect);

            var badRot = PlacementTargetController.EvaluatePlacement(
                new Vector3(1.0f, 2.0f, 3.0f),
                Quaternion.Euler(0f, 140f, 0f),
                target);
            Assert.IsFalse(badRot.IsCorrect);

            var ignoreRotTarget = new PlacementTargetData
            {
                Enabled = true,
                TargetLocation = target.TargetLocation,
                PositionToleranceMeters = 0.10f,
                OrientationToleranceDegrees = null
            };
            var okPosOnly = PlacementTargetController.EvaluatePlacement(
                new Vector3(1.0f, 2.0f, 3.0f),
                Quaternion.Euler(0f, 270f, 0f),
                ignoreRotTarget);
            Assert.IsTrue(okPosOnly.IsCorrect);

            var nullTarget = PlacementTargetController.EvaluatePlacement(Vector3.zero, Quaternion.identity, null);
            Assert.IsFalse(nullTarget.IsCorrect);
        }

        [Test]
        public void ModelExplodedViewController_ComputeRadialDirection_HandlesNormalAndZeroDelta()
        {
            var dir = ModelExplodedViewController.ComputeRadialDirection(new Vector3(2f, 0f, 0f), Vector3.zero);
            Assert.AreEqual(1f, dir.magnitude, 0.0001f);
            Assert.AreEqual(1f, dir.x, 0.0001f);

            var fallback = ModelExplodedViewController.ComputeRadialDirection(Vector3.one, Vector3.one);
            Assert.AreEqual(Vector3.up, fallback);
        }

        [Test]
        public void CopyModelInteractionMetadataFrom_CopiesAllInteractionAndPlacementFields()
        {
            var trigger = new LearningExperienceEngine.DataModel.Trigger
            {
                Id = "t1",
                Type = TriggerType.PlacedCorrect,
                ReactionType = ReactionType.EmitEvent,
                OutputEvent = "valve_installed",
                IsEnabled = true,
                ProximityRadiusMeters = 0.4f,
                KeywordPhrase = "done"
            };

            var source = new ModelContentData
            {
                InteractionEnabled = true,
                Triggers = new List<LearningExperienceEngine.DataModel.Trigger> { trigger },
                AvailableTriggers = new List<TriggerType> { TriggerType.Tap, TriggerType.PlacedCorrect },
                PlacementTarget = new PlacementTargetData
                {
                    Enabled = true,
                    PositionToleranceMeters = 0.08f,
                    ShowGhostTarget = true,
                    ShowGuidingLine = true
                },
                PrimitiveShape = PrimitiveShape.Box,
                InvisibleInPlayMode = true
            };

            var dest = new ModelContentData();
            dest.CopyModelInteractionMetadataFrom(source);

            Assert.IsTrue(dest.InteractionEnabled);
            Assert.AreEqual(1, dest.Triggers.Count);
            Assert.AreEqual("valve_installed", dest.Triggers[0].OutputEvent);
            Assert.AreEqual(2, dest.AvailableTriggers.Count);
            Assert.IsNotNull(dest.PlacementTarget);
            Assert.IsTrue(dest.PlacementTarget.Enabled);
            Assert.AreEqual(0.08f, dest.PlacementTarget.PositionToleranceMeters, 0.0001f);
            Assert.AreEqual(PrimitiveShape.Box, dest.PrimitiveShape);
            Assert.IsTrue(dest.InvisibleInPlayMode);
        }

        [Test]
        public void ContentCapabilities_VideoSupportsJumpToStep_AndModelSupportsPlacementTarget()
        {
            var videoView = CreateComponent<VideoContentView>("VideoViewTest");
            var videoCaps = videoView.GetInteractionCapabilities();
            Assert.IsNotNull(videoCaps);
            Assert.IsTrue(videoCaps.SupportedReactions.Contains(ReactionType.JumpToStep));
            Assert.IsFalse(videoCaps.SupportsPlacementTarget);
            Assert.IsTrue(videoCaps.SupportsVisibleOnStepStart);
            Assert.IsTrue(videoCaps.SupportsPlayOnStepStart);

            var modelView = CreateComponent<ModelContentView>("ModelViewTest");
            var modelCaps = modelView.GetInteractionCapabilities();
            Assert.IsNotNull(modelCaps);
            Assert.IsTrue(modelCaps.SupportsPlacementTarget);
            Assert.IsTrue(modelCaps.SupportedTriggers.Contains(TriggerType.Tap));
            Assert.IsTrue(modelCaps.SupportedTriggers.Contains(TriggerType.PlacedCorrect));
            Assert.IsTrue(modelCaps.SupportedReactions.Contains(ReactionType.PlayAnimation));
            Assert.IsTrue(modelCaps.SupportedReactions.Contains(ReactionType.InjectAiPrompt));
        }
    }
}
