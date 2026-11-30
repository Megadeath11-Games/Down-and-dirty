using System.Collections.Generic;
using FPSBase.Core;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>The water truck's pump panel (at the back, kerb side): look at it to work the pump and the reel.</summary>
    public class WaterPanel : Interactable
    {
        public WaterTruck truck;
        public override string Prompt => truck != null ? truck.PanelPrompt : "";
        public override void Interact(PlayerInteractor player) { }
        public override void GetOptions(List<InteractOption> list) { if (truck != null) truck.PanelOptions(list); }
    }
}
