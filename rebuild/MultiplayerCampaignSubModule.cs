// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// The thematic source remains generated/maintained by the repository build process.
using System;
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.

using HarmonyLib;
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.
// Thematic MPC module. Original declarations are preserved and grouped by responsibility.

using TaleWorlds.CampaignSystem;
using BinaryReader = System.IO.BinaryReader;
using HarmonyLib;
using Helpers;
using MultiplayerCampaign;
using SandBox;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using System;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.CharacterCreationContent;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.GauntletUI;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.ViewModelCollection.InitialMenu;
using TaleWorlds.MountAndBlade;
using TaleWorlds.SaveSystem.Load;
using TaleWorlds.SaveSystem;
using TaleWorlds.ScreenSystem;

namespace MultiplayerCampaign
{


    /*
     * ============================================================
     * MAIN SUBMODULE
     * ============================================================
     */

    public sealed class MultiplayerCampaignSubModule
        : MBSubModuleBase
    {
        internal const string HostSaveName =
            "MCC";

        private static MultiplayerCampaignHost _host;

        private static bool _hostRequested;

        private static bool _hostStarting;

        private static bool _clientRequested;

        private static string _clientAddress;

        private static bool _loadingTransferredWorld;

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();

            HostConsole.Initialize();

            HostConsole.WriteLine(
                "[*] Multiplayer Campaign loaded."
            );

            new Harmony(
                "MultiplayerCampaign"
            ).PatchAll();
        }

        protected override void OnApplicationTick(float dt)
        {
            base.OnApplicationTick(dt);

            // This submodule is the single owner of client networking and campaign-transfer ticks.
            RunApplicationStep("Character-creation tick", () => MpcNativeCharacterCreationFix.Tick(dt));
            RunApplicationStep(
                "Pending client-exit tick",
                () => MultiplayerCampaignRebuildLayer.MpcNetworkReconnectController.ProcessPendingClientExit()
            );

            RunApplicationStep(
                "Network receive tick",
                () =>
                {
                    MultiplayerNetworkClient networkClient = MultiplayerNetworkClient.Instance;
                    if (networkClient != null)
                        networkClient.Update();
                }
            );

            RunApplicationStep(
                "Campaign receive watchdog",
                () => MultiplayerWorldTransfer.TickTimeout()
            );

            // Advance transfer state on the game thread, including while there is no Campaign.
            RunApplicationStep(
                "Client campaign-transfer tick",
                () => MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer.Tick(dt)
            );

            // Do not touch the previous or partially loaded Campaign while it is being replaced.
            if (Campaign.Current != null &&
                !MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer.IsTransferPending)
            {
                RunApplicationStep(
                    "Campaign network-runtime tick",
                    () => MultiplayerCampaignRebuildLayer.MpcNetworkRuntime.Tick(dt)
                );
            }
        }

        private static void RunApplicationStep(string stage, Action action)
        {
            if (action == null)
                return;

            try
            {
                action();
            }
            catch (Exception ex)
            {
                HostConsole.WriteLine(
                    "[!] " + stage + " failed without aborting the game:" +
                    Environment.NewLine + ex
                );
            }
        }

        protected override void OnGameStart(
            Game game,
            IGameStarter gameStarter)
        {
            base.OnGameStart(
                game,
                gameStarter
            );

            if (
                game.GameType is Campaign &&
                gameStarter is CampaignGameStarter starter)
            {
                starter.AddBehavior(
                    new MultiplayerCampaignBehavior()
                );
            }
        }

        public static void RequestHost()
        {
            _hostRequested = true;
            _clientRequested = false;
            _clientAddress = null;
        }

        public static bool IsHostRequested()
        {
            return _hostRequested;
        }

        public static void RequestClient(
            string ip)
        {
            _clientRequested =
                !string.IsNullOrWhiteSpace(ip);

            _clientAddress =
                _clientRequested
                    ? ip.Trim()
                    : null;

            _hostRequested = false;
        }

        public static void CancelClientRequest()
        {
            _clientRequested = false;
            _clientAddress = null;
        }

        public static void StartClientIfReady()
        {
            if (
                !_clientRequested ||
                string.IsNullOrWhiteSpace(
                    _clientAddress))
            {
                return;
            }

            string ip = _clientAddress;
            _clientAddress = null;
            _clientRequested = false;

            HostConsole.WriteLine(
                "[*] Connecting to Host. Waiting for the authoritative host campaign..."
            );

            MultiplayerNetworkClient
                .Instance
                .Connect(ip);
        }

        public static void BeginTransferredWorldLoad()
        {
            _loadingTransferredWorld = true;
        }

        public static void EndTransferredWorldLoad()
        {
            _loadingTransferredWorld = false;
        }

        public static bool IsLoadingTransferredWorld()
        {
            return _loadingTransferredWorld;
        }

        internal static MultiplayerCampaignHost GetHost()
        {
            return _host;
        }

        public static void StopHost()
        {
            MultiplayerCampaignHost host =
                _host;

            _host = null;
            _hostRequested = false;

            if (host != null)
            {
                host.Stop();
            }
        }

        /*
         * ========================================================
         * LOAD MCC HOST
         * ========================================================
         */

        public static bool LoadHostCampaign()
        {
            string stage = "checking current campaign";

            try
            {
                if (Campaign.Current != null)
                {
                    HostConsole.WriteLine(
                        "[*] MCC already loaded. Reusing current Campaign."
                    );
                    return true;
                }

                stage = "checking MCC save slot";
                HostConsole.WriteLine("[HOST LOAD] Checking MCC save slot.");

                if (!MBSaveLoad.IsSaveGameFileExists(HostSaveName))
                {
                    HostConsole.WriteLine("[!] MCC save was not found.");
                    return false;
                }

                stage = "reading MCC save data";
                HostConsole.WriteLine("[HOST LOAD] Reading MCC save data.");

                LoadResult result = MBSaveLoad.LoadSaveGameData(HostSaveName);
                if (result == null || !result.Successful)
                {
                    HostConsole.WriteLine("[!] MCC save could not be loaded.");
                    return false;
                }

                stage = "constructing SandboxGameManager";
                HostConsole.WriteLine("[HOST LOAD] Constructing SandboxGameManager.");

                SandBoxGameManager manager = new SandBoxGameManager(result);

                // Remove the MPC overlay before handing control to Bannerlord's campaign state machine.
                try
                {
                    ScreenManager.PopScreen();
                    HostConsole.WriteLine("[*] Closed the Multiplayer Campaign screen before starting MCC.");
                }
                catch (Exception screenError)
                {
                    HostConsole.WriteLine("[!] Could not close the Multiplayer Campaign screen: " + screenError);
                }

                stage = "calling MBGameManager.StartNewGame";
                HostConsole.WriteLine("[HOST LOAD] Starting the saved MCC campaign.");

                MBGameManager.StartNewGame(manager);

                HostConsole.WriteLine("[HOST LOAD] StartNewGame returned; waiting for Campaign initialization.");
                return true;
            }
            catch (Exception ex)
            {
                HostConsole.WriteLine(
                    "[!] MCC load failed at stage '" + stage + "':" +
                    Environment.NewLine + ex
                );
                return false;
            }
        }

        /*
         * ========================================================
         * START HOST
         * ========================================================
         */

        public static void StartHostIfReady()
        {
            if (!_hostRequested || _host != null || _hostStarting)
                return;

            if (Campaign.Current == null)
                return;

            _hostStarting = true;
            MultiplayerCampaignHost host = null;
            string stage = "creating session id";

            try
            {
                HostConsole.WriteLine("[HOST START] Beginning host startup.");

                MultiplayerSessionId.CreateWorldId(HostSaveName);

                stage = "setting host session state";
                HostConsole.WriteLine("[HOST START] Setting host session state.");
                MultiplayerSessionState.StartHost();

                stage = "constructing TCP host";
                HostConsole.WriteLine("[HOST START] Constructing TCP host.");
                host = new MultiplayerCampaignHost(LocalPlayerState.GetDisplayName());
                _host = host;

                stage = "starting TCP listener on port 25565";
                HostConsole.WriteLine("[HOST START] Starting TCP listener on port 25565.");
                host.Start();

                if (!host.IsRunning)
                {
                    _host = null;
                    _hostRequested = false;
                    MultiplayerSessionState.Reset();
                    MultiplayerSessionId.Reset();

                    HostConsole.WriteLine(
                        "[!] LAN host could not start. " +
                        "Check whether TCP port 25565 is already in use."
                    );
                    return;
                }

                HostConsole.WriteLine(
                    "[*] Host startup complete. World session: " +
                    MultiplayerSessionId.Get()
                );
            }
            catch (Exception ex)
            {
                try { host?.Stop(); } catch { }
                _host = null;
                _hostRequested = false;
                MultiplayerSessionState.Reset();
                MultiplayerSessionId.Reset();

                HostConsole.WriteLine(
                    "[!] HOST START FAILED at stage '" + stage + "':" +
                    Environment.NewLine + ex
                );
            }
            finally
            {
                _hostStarting = false;
            }
        }

        /*
         * ========================================================
         * GAME END
         * ========================================================
         */

        public override void OnGameEnd(
            Game game)
        {
            /*
             * When Client's old Campaign is destroyed while
             * the transferred MCC Campaign is being loaded,
             * TCP must remain alive.
             */

            bool preserveTransferredConnection =
                MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer
                    .ShouldPreserveConnectionOnGameEnd(game);

            if (_loadingTransferredWorld || preserveTransferredConnection)
            {
                base.OnGameEnd(game);
                return;
            }

            RemotePlayerManager.Clear();

            StopHost();

            MultiplayerNetworkClient
                .Instance
                .Disconnect();

            MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer
                .MarkTransferredSessionEnded();

            base.OnGameEnd(game);
        }

        protected override void OnSubModuleUnloaded()
        {
            bool preserveTransferredSession =
                MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer
                    .ShouldPreserveConnectionOnSubModuleUnload() ||
                _loadingTransferredWorld;

            if (!preserveTransferredSession)
            {
                RemotePlayerManager.Clear();
                StopHost();
                MultiplayerNetworkClient.Instance.Disconnect();
                MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer
                    .MarkTransferredSessionEnded();
            }

            _clientRequested = false;
            _clientAddress = null;
            base.OnSubModuleUnloaded();
        }
    
    [HarmonyPatch(
        typeof(SandBoxGameManager),
        "OnLoadFinished"
    )]
    internal static class MpcLocalCampaignLoadPatch
    {
        private static void Postfix()
        {
            try
            {
                MultiplayerCampaignSubModule
                    .StartClientIfReady();
            }
            catch (Exception ex)
            {
                HostConsole.WriteLine(
                    "[!] Client session start failed: " +
                    ex.Message
                );
            }
        }
    }
    }

}

