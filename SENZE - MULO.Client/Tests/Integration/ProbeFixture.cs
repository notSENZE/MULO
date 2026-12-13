using System;
using System.Collections.Generic;
using DrakiaXYZ.BigBrain.Brains;
using EFT;

namespace Senze.Mulo.IntegrationTests
{
    public static class MuloTestProbeRegistration
    {
        public static event Action<string> Trace;

        public static int Register()
        {
            return BrainManager.AddCustomLayer(typeof(MuloProbeLayer), new List<string> { "Mulo" }, 116,
                new List<WildSpawnType> { (WildSpawnType)947321 });
        }

        internal static void Report(string message)
        {
            Trace?.Invoke("Mulo integration: " + message);
        }
    }

    public enum MuloProbeStage
    {
        Observe,
        Prepare
    }

    public sealed class MuloProbeStep : CustomLayer.ActionData
    {
        public MuloProbeStage Stage { get; }
        public int Updates { get; private set; }
        public bool Completed => Updates >= 30;

        public MuloProbeStep(MuloProbeStage stage)
        {
            Stage = stage;
        }

        public void Advance(MuloProbeStage stage)
        {
            if (Stage == stage && !Completed)
                Updates++;
        }
    }

    public sealed class MuloProbeLayer : CustomLayer
    {
        private int _sequence;
        private MuloProbeStep _step;

        public MuloProbeLayer(BotOwner owner, int priority) : base(owner, priority) { }

        public override string GetName() => "MuloIntegration";

        public override bool IsActive()
        {
            return !(_sequence >= 3 && _step != null && _step.Completed);
        }

        public override CustomLayer.Action GetNextAction()
        {
            _sequence++;
            var stage = _sequence == 2 ? MuloProbeStage.Prepare : MuloProbeStage.Observe;
            _step = new MuloProbeStep(stage);
            var type = stage == MuloProbeStage.Observe ? typeof(MuloProbeObserve) : typeof(MuloProbePrepare);
            return new CustomLayer.Action(type, "Mulo integration step " + _sequence, _step);
        }

        public override bool IsCurrentActionEnding() => _step != null && _step.Completed;

        public override void Start() => MuloTestProbeRegistration.Report("layer.start");

        public override void Stop() => MuloTestProbeRegistration.Report("layer.stop; selected steps=" + _sequence);
    }

    public sealed class MuloProbeObserve : CustomLogic
    {
        private bool _running;

        public MuloProbeObserve(BotOwner owner) : base(owner) { }

        public override void Start()
        {
            _running = true;
            MuloTestProbeRegistration.Report("observe.start");
        }

        public override void Update(CustomLayer.ActionData data)
        {
            if (!_running)
                throw new InvalidOperationException("Observe updated without Start.");
            if (data is MuloProbeStep step && step.Stage == MuloProbeStage.Observe)
                step.Advance(MuloProbeStage.Observe);
        }

        public override void Stop()
        {
            _running = false;
            MuloTestProbeRegistration.Report("observe.stop");
        }
    }

    public sealed class MuloProbePrepare : CustomLogic
    {
        private bool _running;

        public MuloProbePrepare(BotOwner owner) : base(owner) { }

        public override void Start()
        {
            _running = true;
            MuloTestProbeRegistration.Report("prepare.start");
        }

        public override void Update(CustomLayer.ActionData data)
        {
            if (!_running)
                throw new InvalidOperationException("Prepare updated without Start.");
            if (data is MuloProbeStep step && step.Stage == MuloProbeStage.Prepare)
                step.Advance(MuloProbeStage.Prepare);
        }

        public override void Stop()
        {
            _running = false;
            MuloTestProbeRegistration.Report("prepare.stop");
        }
    }
}

