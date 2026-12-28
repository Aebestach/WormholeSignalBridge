using System.Linq;
using System.Reflection;
using RealAntennas;
using UnityEngine;

namespace WormholeSignalBridge
{
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    internal sealed class WormholeBridgeBootstrap : MonoBehaviour
    {
        private RACommNetwork network;
        private EventData<RACommNetwork> injectLinks;

        private void Start()
        {
            if (HighLogic.CurrentGame == null || !DependencyChecker.Verify())
                return;

            WormholeRegistry.Refresh();
            WormholeMouthScienceResults.RegisterAll();

            // Resolve the optional static hook once so the same DLL also loads on older RA versions.
            injectLinks = typeof(RACommNetwork)
                .GetField("InjectLinks", BindingFlags.Public | BindingFlags.Static)
                ?.GetValue(null) as EventData<RACommNetwork>;
            injectLinks?.Add(OnInjectLinks);

            GameEvents.CommNet.OnNetworkInitialized.Add(OnNetworkInitialized);
            OnNetworkInitialized();
        }

        private void OnNetworkInitialized()
        {
            RACommNetwork current = RACommNetScenario.RACN;
            if (current == null || ReferenceEquals(current, network))
                return;

            // Applying game settings replaces the network, including its nodes and instance events.
            DetachNetwork();
            network = current;
            network.OnNetworkPreUpdate += OnNetworkPreUpdate;
            if (injectLinks == null)
                network.NetworkUpdateComplete.Add(OnNetworkUpdateComplete);

            WormholeMouthNodeManager.EnsureSynced(network, WormholeSettings.Current);
            Log.Info($"RealAntennas link injection via {(injectLinks != null ? "InjectLinks" : "NetworkUpdateComplete")}.");
        }

        private void OnDestroy()
        {
            GameEvents.CommNet.OnNetworkInitialized.Remove(OnNetworkInitialized);
            injectLinks?.Remove(OnInjectLinks);
            DetachNetwork();
        }

        private void DetachNetwork()
        {
            if (network == null)
                return;

            network.OnNetworkPreUpdate -= OnNetworkPreUpdate;
            if (injectLinks == null)
                network.NetworkUpdateComplete.Remove(OnNetworkUpdateComplete);

            WormholeMouthNodeManager.ReleaseLocal(network, suppressTopologyRefresh: true);
            network = null;
        }

        private void OnNetworkPreUpdate()
        {
            if (network == null)
                return;

            WormholeRegistry.Refresh();
            WormholeMouthNodeManager.EnsureSynced(network, WormholeSettings.Current);
        }

        private void OnNetworkUpdateComplete() => OnInjectLinks(network);

        private void OnInjectLinks(RACommNetwork current)
        {
            if (current == null)
                return;

            WormholeRegistry.Refresh();
            WormholeMouthScienceResults.RegisterAll();
            WormholeLinkBuilder.InjectLinks(current);
        }
    }

    internal static class DependencyChecker
    {
        internal static bool Verify()
        {
            bool hasRealAntennas = AssemblyLoader.loadedAssemblies.Any(a => a.assembly.GetName().Name == "RealAntennas");
            bool hasKex = AssemblyLoader.loadedAssemblies.Any(a => a.assembly.GetName().Name == "KEX-Wormholes");

            if (!hasRealAntennas)
            {
                Log.Error("RealAntennas is required but was not found.");
                return false;
            }

            if (!hasKex)
            {
                Log.Error("KEX-Wormholes (Kopernicus Expansion Continued) is required but was not found.");
                return false;
            }

            return true;
        }
    }
}
