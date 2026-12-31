using System;
using Cysharp.Threading.Tasks;
using Fusion;
using LearningExperienceEngine.DataModel;
using MemoryPack;
using UnityEngine;

namespace MirageXR.View
{
    [RequireComponent(typeof(ContentView), typeof(NetworkObject))]
    public class NetworkContent : NetworkBehaviour
    {
        [SerializeField, ReadOnly] private int dataSize;
        [SerializeField, ReadOnly] private string contentId;

        [Networked] private Guid ContentId { get; set; }
        [Networked, OnChangedRender(nameof(OnDataSizeChanged))] private int DataSize { get; set; }
        [Networked, Capacity(4096), OnChangedRender(nameof(OnDataChanged))] private NetworkArray<byte> Data { get; }

        private Content Content
        {
            get
            {
                if (DataSize <= 0)
                {
                    return null;
                }

                var bytes = new byte[DataSize];
                for (var i = 0; i < bytes.Length; i++)
                {
                    bytes[i] = Data[i];
                }
                var content = MemoryPackSerializer.Deserialize<Content>(bytes);
                return content;
            }
            set
            {
                if (value == null)
                {
                    throw new ArgumentNullException(nameof(value));
                }

                var bytes = MemoryPackSerializer.Serialize(value);
                if (bytes.Length > Data.Length)
                {
                    throw new IndexOutOfRangeException($"Step data is too big ({bytes.Length})");
                }

                DataSize = bytes.Length;
                for (var i = 0; i < bytes.Length; i++)
                {
                    Data.Set(i, bytes[i]);
                }
            }
        }

        private ContentView _contentView;
        private NetworkObject _netObject;
        private bool _isContentInitialized;

        public override void Spawned()
        {
            base.Spawned();

            _contentView = GetComponent<ContentView>();
            _netObject = GetComponent<NetworkObject>();
            OnDataChanged();
            OnDataSizeChanged();

            /*if (_netObject.HasStateAuthority)
            {
                _netObject.ReleaseStateAuthority();
            }*/
        }

        public void Initialize(Content content)
        {
            if (Object.Runner.IsSharedModeMasterClient)
            {
                ContentId = content.Id;
                Content = content;
            }
        }

        private void Start()
        {
            InitializeContentViewAsync().Forget();
        }

        private async UniTaskVoid InitializeContentViewAsync()
        {
            var initialContent = Content;
            if (initialContent != null && _contentView != null)
            {
                await _contentView.InitializeAsync(initialContent);
                _isContentInitialized = true;
            }
            if (_contentView != null)
            {
                _contentView.OnManipulationStartedEvent.AddListener(OnManipulationStarted);
                _contentView.OnManipulationEvent.AddListener(OnManipulation);
                _contentView.OnManipulationEndedEvent.AddListener(OnManipulationEnded);
            }
        }

        private void OnManipulationStarted(Transform target)
        {
            // if (!_netObject.HasStateAuthority)
            // {
            //     _netObject.RequestStateAuthority();
            // }
        }

        private void OnManipulation(Transform target)
        {
            if (!_netObject.HasStateAuthority)
            {
                Rpc_Manipulation(target.position, target.rotation, target.localScale);
            }
        }

        private void OnManipulationEnded(Transform target)
        {
            Rpc_ManipulationEnded(target.position, target.rotation, target.localScale);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void Rpc_Manipulation(Vector3 position, Quaternion rotation, Vector3 scale)
        {
            SetLocation(position, rotation, scale);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void Rpc_ManipulationEnded(Vector3 position, Quaternion rotation, Vector3 scale)
        {
            SetLocation(position, rotation, scale);
            UpdateContentLocation(transform.localPosition, transform.localRotation, transform.localScale);
        }

        private void SetLocation(Vector3 position, Quaternion rotation, Vector3 scale)
        {
            transform.position = position;
            transform.rotation = rotation;
            transform.localScale = scale;
        }

        private void UpdateContentLocation(Vector3 position, Quaternion rotation, Vector3 scale)
        {
            var content = _contentView.GetContent();
            content.Location.Position = position;
            content.Location.Rotation = rotation.eulerAngles;
            content.Location.Scale = scale;
            RootObject.Instance.LEE.ContentManager.UpdateContent(content);
        }

        public void UpdateView(Content content)
        {
            if (Object.Runner.IsSharedModeMasterClient)
            {
                ContentId = content.Id;
                Content = content;
            }
        }

        public void RequestModelTransformUpdate(Vector3 localPos, Vector3 localEuler, Vector3 localScale, float modelScale, bool fitToScreen, bool resetPosition)
        {
            Rpc_UpdateModelTransform(localPos, localEuler, localScale, modelScale, fitToScreen, resetPosition);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void Rpc_UpdateModelTransform(Vector3 localPos, Vector3 localEuler, Vector3 localScale, float modelScale, bool fitToScreen, bool resetPosition)
        {
            var content = _contentView?.GetContent();
            if (content == null)
            {
                return;
            }

            content.Location.Position = localPos;
            content.Location.Rotation = localEuler;
            content.Location.Scale = localScale;
            if (content is Content<ModelContentData> modelContent && modelContent.ContentData != null)
            {
                modelContent.ContentData.Scale = modelScale;
                modelContent.ContentData.FitToScreen = fitToScreen;
                modelContent.ContentData.ResetPosition = resetPosition;
            }
            transform.SetLocalPositionAndRotation(localPos, Quaternion.Euler(localEuler));
            transform.localScale = localScale;
            RootObject.Instance.LEE.ContentManager.UpdateContent(content);
        }

        private void OnDataChanged()
        {
            if (!_isContentInitialized)
            {
                return;
            }

            var content = Content;
            if (content != null && _contentView != null)
            {
                contentId = content.Id.ToString();
                _contentView.UpdateContent(content);
            }
        }

        private void OnDataSizeChanged()
        {
            dataSize = DataSize;
        }
    }
}