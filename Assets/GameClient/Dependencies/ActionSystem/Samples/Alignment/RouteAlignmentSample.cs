using System;
using ATEditor;
using UnityEngine;

namespace ActionSystem.Samples
{
    [RequireComponent(typeof(ActionDirector))]
    public sealed class RouteAlignmentSample : MonoBehaviour, IServiceProvider, IActionEventReceiver
    {
        [SerializeField] private ActionConfigAsset _source;
        [SerializeField] private ActionConfigAsset _eventOnlySource;
        [SerializeField] private InputDefinition _input;
        [SerializeField] private bool _allowEvents = true;
        private ActionController _controller;

        public object GetService(Type type) => type == typeof(IActionEventReceiver) ? this : null;
        public bool CanReceive(EventDefinition definition) => _allowEvents;
        public void Receive(EventDefinition definition, RouteExecutionContext context) =>
            Debug.Log($"[Alignment] Event {definition.SemanticName} request={context.Request.RequestId}", this);

        private void OnEnable()
        {
            _controller = new ActionController(new ATEditorPlaybackAdapter(GetComponent<ActionDirector>()), this);
            _controller.Started += session => Debug.Log($"[Alignment] Started {session.Action.DisplayName}", this);
            _controller.Failed += session => Debug.LogException(session.Error, this);
            _controller.RequestExecuted += result => Debug.Log($"[Alignment] request={result.Request.RequestId}" +
                $" status={result.Status} {result.Reason}", this);
        }

        private void Update()
        {
            _controller?.SetPresentationTimeScale(Time.timeScale);
            _controller?.Tick(Time.deltaTime);
        }

        private void Submit(ActionConfigAsset source)
        {
            if (_controller == null) return;
            _controller.ForcePlay(source);
            _controller.Tick(1.5f);
            var receipt = _controller.SubmitInput(new InputSignal(_input, InputPhase.Started,
                Vector2.right, true, Time.realtimeSinceStartupAsDouble));
            Debug.Log($"[Alignment] accepted={receipt.Accepted} {receipt.Reason}", this);
            _controller.Tick(0f);
        }

        [ContextMenu("1 Event - Action - Event")]
        public void ShowOrderedTargets() => Submit(_source);

        [ContextMenu("2 Events only - Keep source action playing")]
        public void ShowEventsOnly() => Submit(_eventOnlySource);

        private void OnDisable()
        {
            _controller?.Dispose();
            _controller = null;
        }
    }
}
