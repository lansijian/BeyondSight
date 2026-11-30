// The simulation scene's only object (2026-11-30, AR01): XRSimulation.unity.
//
// Its Awake runs before BootEntry (AfterSceneLoad), so the game then boots as an XRSimulation launch: the
// PC camera, the battle, and the simulated XR source driven by SimulatedInputDriver instead of the
// Desktop source. Nothing else is in the scene: as in Boot.unity, the runtime makes everything.
using UnityEngine;

namespace BeyondSight.Boot
{
    public sealed class XRSimulationBoot : MonoBehaviour
    {
        void Awake()
        {
            LaunchConfiguration.Override(AppLaunchMode.XRSimulation);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // AR02: the spatial simulator (a head and two hands that are made up) starts the game itself.
            gameObject.AddComponent<SpatialSimulator>();
#endif
        }
    }
}
