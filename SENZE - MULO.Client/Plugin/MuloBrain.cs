using DrakiaXYZ.BigBrain.Brains;
using EFT;
namespace Senze.Mulo.Client
{
    internal sealed class MuloBrain : BaseBrain
    {
        public MuloBrain(BotOwner owner) : base(owner)
        {
            MuloRaid.Encounters[owner] = new MuloEncounter(owner);
            TryAddLayer(1, new AvoidDangerLayer(owner, 130), true);
            TryAddLayer(2, new MalfunctionLayer(owner, 120), true);
            Plugin.LogEncounter("Mulo brain: native danger/malfunction; BigBrain encounter actions; native Partisan trap actions.");
        }
        public override string ShortName() => "Mulo";
        public override BotEventsPriority EventsPriority() => null;
        public override void Dispose()
        {
            if (MuloRaid.Encounters.TryGetValue(_owner, out var encounter)) encounter.Dispose();
            MuloRaid.Encounters.Remove(_owner);
            base.Dispose();
        }
    }
    internal sealed class MuloBossLogic : BossPartisan
    {
        public MuloBossLogic(BotOwner owner, BotBoss boss) : base(owner, boss) { }
        public override void Activate() { }
        public override void Dispose() { }
        public override void BossLogicUpdate() { }
    }
    public sealed class MuloCoreLayer : CustomLayer
    {
        public MuloCoreLayer(BotOwner owner, int priority) : base(owner, priority) { }
        public override string GetName() => "MuloCore";
        public override bool IsActive()
        {
            return MuloRaid.IsMulo(BotOwner) && MuloRaid.Timing != null
                && MuloRaid.Encounters.TryGetValue(BotOwner, out var encounter) && encounter.HasTarget;
        }
        public override CustomLayer.Action GetNextAction()
        {
            var order = MuloRaid.Encounters[BotOwner].NextOrder();
            var type = typeof(MuloObserveAction);
            if (order.Kind == MuloOrderKind.Move) type = typeof(MuloMoveAction);
            else if (order.Kind == MuloOrderKind.Prepare) type = typeof(MuloPrepareAction);
            else if (order.Kind == MuloOrderKind.Fire) type = typeof(MuloFireAction);
            else if (order.Kind == MuloOrderKind.Plant) type = typeof(MuloPlantAction);
            else if (order.Kind == MuloOrderKind.Smoke) type = typeof(MuloSmokeThrowAction);
            else if (order.Kind == MuloOrderKind.Heal) type = typeof(MuloHealAction);
            return new CustomLayer.Action(type, order.Reason, order);
        }
        public override bool IsCurrentActionEnding()
        {
            return MuloRaid.Encounters[BotOwner].Current?.Result != MuloOrderResult.Running;
        }
    }
}
