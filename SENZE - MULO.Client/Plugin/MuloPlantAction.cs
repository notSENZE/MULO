using DrakiaXYZ.BigBrain.Brains;
using EFT;

namespace Senze.Mulo.Client
{
    public sealed class MuloPlantAction : CustomLogic
    {
        private MuloOrder _order;
        public MuloPlantAction(BotOwner owner) : base(owner) { }
        public override void Start() { _order = null; }
        public override void Update(CustomLayer.ActionData data)
        {
            if (!(data is MuloOrder order) || order.Kind != MuloOrderKind.Plant || order.Result != MuloOrderResult.Running) return;
            var traps = MuloRaid.Encounters[BotOwner].Traps;
            if (_order != order)
            {
                _order = order;
                BotOwner.StopMove();
                BotOwner.Sprint(false);
                BotOwner.ShootData.EndShoot();
                traps.Begin(order);
            }
            if (order.Result == MuloOrderResult.Running) traps.UpdatePlant(order);
        }
        public override void Stop()
        {
            if (_order == null) return;
            if (_order.Result == MuloOrderResult.Running) _order.Result = MuloOrderResult.Interrupted;
            BotOwner.SetPose(1f);
        }
    }
}
