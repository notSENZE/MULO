using DrakiaXYZ.BigBrain.Brains;
using EFT;

namespace Senze.Mulo.Client
{
    public sealed class MuloSmokeThrowAction : CustomLogic
    {
        private MuloOrder _order;
        public MuloSmokeThrowAction(BotOwner owner) : base(owner) { }
        public override void Start() { _order = null; }

        public override void Update(CustomLayer.ActionData data)
        {
            if (!(data is MuloOrder order) || order.Kind != MuloOrderKind.Smoke || order.Result != MuloOrderResult.Running) return;
            var smoke = MuloRaid.Encounters[BotOwner].Smoke;
            if (_order != order)
            {
                _order = order;
                BotOwner.StopMove();
                BotOwner.Sprint(false);
                BotOwner.ShootData.EndShoot();
                smoke.BeginObservation(order);
            }
            smoke.UpdateObservation(order);
        }

        public override void Stop()
        {
            if (_order == null) return;
            if (MuloRaid.Encounters.TryGetValue(BotOwner, out var encounter)) encounter.Smoke.StopObservation(_order);
        }
    }
}
