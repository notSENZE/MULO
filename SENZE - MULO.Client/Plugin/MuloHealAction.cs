using DrakiaXYZ.BigBrain.Brains;
using EFT;
using UnityEngine;

namespace Senze.Mulo.Client
{
    public sealed class MuloHealAction : CustomLogic
    {
        private MuloOrder _order;
        private float _nextCheck;
        private bool _wasUsing;

        public MuloHealAction(BotOwner owner) : base(owner) { }
        public override void Start() { _order = null; _wasUsing = false; _nextCheck = 0f; }

        public override void Update(CustomLayer.ActionData data)
        {
            if (!(data is MuloOrder order) || order.Kind != MuloOrderKind.Heal || order.Result != MuloOrderResult.Running) return;
            if (_order != order)
            {
                _order = order;
                BotOwner.StopMove();
                BotOwner.Sprint(false);
                BotOwner.ShootData.EndShoot();
                BotOwner.BotLay.IsLay = false;
                BotOwner.SetPose(0f);
            }
            if (!MuloRaid.Encounters[BotOwner].HealingSafe)
            {
                order.Result = MuloOrderResult.Interrupted;
                return;
            }
            var firstAid = BotOwner.Medecine.FirstAid;
            if (_wasUsing && !firstAid.Using)
            {
                _wasUsing = false;
                Plugin.LogEncounter("Mulo native first aid use ended; checking remaining injuries.");
            }
            if (Time.time >= order.Until)
            {
                order.Result = MuloOrderResult.Finished;
                return;
            }
            if (BotOwner.Medecine.Using || Time.time < _nextCheck) return;
            _nextCheck = Time.time + 0.5f;
            if (BotOwner.WeaponManager.Reload.Reloading)
            {
                BotOwner.WeaponManager.Reload.TryStopReload();
                return;
            }
            firstAid.Refresh();
            var canStart = firstAid.ShallStartUse();
            if (!firstAid.Damaged || !firstAid.HaveSmth2Use)
            {
                order.Result = MuloOrderResult.Finished;
                return;
            }
            if (!canStart) return;
            firstAid.TryApplyToCurrentPart();
            _wasUsing = firstAid.Using;
            Plugin.LogEncounter("Mulo native first aid requested: using=" + _wasUsing
                + ", bleeding=" + firstAid.IsBleeding + ", bodyPart=" + firstAid._bodyPartToHeal + ".");
        }

        public override void Stop()
        {
            if (_order == null) return;
            if (BotOwner.Medecine.FirstAid.Using) BotOwner.Medecine.FirstAid.CancelCurrent();
            Plugin.LogEncounter("Mulo first aid action ended: " + _order.Result + ".");
            _order = null;
        }
    }
}
