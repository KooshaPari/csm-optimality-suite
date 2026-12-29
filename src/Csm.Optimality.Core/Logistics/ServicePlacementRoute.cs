using System;
using System.Collections.Generic;

namespace Csm.Optimality.Core.Logistics
{
    /// <summary>Placement routing only. Props are decorative, not simulated service lots.</summary>
    public readonly struct ServicePlacementRoute
    {
        public string Tool { get; }
        public int PhysicalSlot { get; }
        public string PropId { get; }
        public bool Available => !string.IsNullOrEmpty(Tool);
        private ServicePlacementRoute(string tool, int physicalSlot, string propId)
        {
            Tool = tool;
            PhysicalSlot = physicalSlot;
            PropId = propId;
        }

        public static ServicePlacementRoute Resolve(int logicalSlot, int physicalSlot,
            IReadOnlyCollection<string>? loadedPropIds, bool eraHintsLoaded)
        {
            if (!PackPrefabResolver.IsDlc1Slot(logicalSlot))
                return new ServicePlacementRoute(string.Empty, -1, string.Empty);
            if (physicalSlot >= 0 && physicalSlot < 32)
                return new ServicePlacementRoute("Depot", physicalSlot, string.Empty);
            PackPrefabBinding binding = PackPrefabResolver.Resolve(logicalSlot, loadedPropIds, eraHintsLoaded);
            return new ServicePlacementRoute(binding.IsCustom ? "Props" : string.Empty, -1, binding.PropId);
        }

        /// <summary>Validate the runtime prop index before changing tools. Never select an unrelated prop.</summary>
        public bool TryActivate(Func<string, int> resolveProp, Action<string> switchTool,
            Action<int> selectProp, Action<int> selectService)
        {
            if (!Available) return false;
            if (Tool == "Props")
            {
                int index = resolveProp(PropId);
                if (index < 0) return false;
                switchTool(Tool);
                selectProp(index);
            }
            else
            {
                selectService(PhysicalSlot);
                switchTool(Tool);
            }
            return true;
        }
    }
}
