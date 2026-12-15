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
using TaleWorlds.CampaignSystem.Settlements;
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





















/*
 * ============================================================
 * WORLD PARTY SYNCHRONIZER
 * ============================================================
 */























// ============================================================
// WORLD TRANSFER PACKET BUILDER
// ============================================================

internal static class WorldTransferPacketBuilder
{
    public static byte[] BuildBegin(
        long length)
    {
        if (length <= 0)
        {
            return null;
        }

        return
            NetworkProtocol.CreatePayload(
                writer =>
                {
                    writer.Write(
                        length
                    );

                    writer.Write(
                        MultiplayerSessionId
                            .Get()
                    );
                }
            );
    }

    public static byte[] BuildChunk(
        byte[] data)
    {
        if (
            data == null ||
            data.Length == 0)
        {
            return null;
        }

        if (
            data.Length >
            64 * 1024)
        {
            throw new InvalidOperationException(
                "World chunk is too large."
            );
        }

        return data;
    }

    public static byte[] BuildComplete()
    {
        return
            NetworkProtocol.CreatePayload(
                writer =>
                {
                    writer.Write(
                        MultiplayerSessionId
                            .Get()
                    );

                    writer.Write(
                        DateTime.UtcNow.Ticks
                    );
                }
            );
    }

    public static string ComputeSha256(byte[] data)
    {
        if (data == null)
            throw new ArgumentNullException("data");

        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(data);
            return BitConverter.ToString(hash).Replace("-", "");
        }
    }

    public static byte[] BuildReceiptAck(byte[] data)
    {
        if (data == null)
            throw new ArgumentNullException("data");

        string hash = ComputeSha256(data);
        return NetworkProtocol.CreatePayload(writer =>
        {
            writer.Write(MultiplayerSessionId.Get());
            writer.Write((long)data.LongLength);
            writer.Write(hash);
        });
    }

    public static bool ValidateReceiptAck(
        byte[] payload,
        string expectedSessionId,
        long expectedLength,
        string expectedHash,
        out string error)
    {
        error = null;
        try
        {
            using (MemoryStream stream = new MemoryStream(payload ?? Array.Empty<byte>()))
            using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8, true))
            {
                string sessionId = reader.ReadString();
                long length = reader.ReadInt64();
                string hash = reader.ReadString();

                if (stream.Position != stream.Length)
                    throw new InvalidDataException("Unexpected data in the client receipt acknowledgement.");

                if (!string.Equals(sessionId, expectedSessionId, StringComparison.Ordinal))
                {
                    error = "The client receipt belongs to a different world session.";
                    return false;
                }

                if (length != expectedLength)
                {
                    error = "The client acknowledged " + length + " bytes; expected " + expectedLength + ".";
                    return false;
                }

                if (!string.Equals(hash, expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    error = "The client received campaign data, but its SHA-256 checksum does not match the host save.";
                    return false;
                }

                return true;
            }
        }
        catch (Exception ex)
        {
            error = "Invalid client receipt acknowledgement: " + ex.Message;
            return false;
        }
    }
}





















/*
 * ============================================================
 * WORLD TRANSFER
 * ============================================================
 */

public static class MultiplayerWorldTransfer
{
    private static readonly object Sync =
        new object();

    private static MemoryStream _receiveStream;

    private static long _expectedLength;

    private static long _receivedLength;

    private static bool _receiving;

    private static bool _complete;

    private static byte[] _worldData;
    private static string _receivingSessionId = "";
    private static DateTime _receiveStartedUtc = DateTime.MinValue;

    public static bool IsReceiving
    {
        get
        {
            lock (Sync)
            {
                return _receiving;
            }
        }
    }

    public static bool IsComplete
    {
        get
        {
            lock (Sync)
            {
                return _complete;
            }
        }
    }


    /*
     * ========================================================
     * WORLD BEGIN
     * ========================================================
     */

    public static void HandleWorldBegin(byte[] payload)
    {
        if (payload == null || payload.Length == 0)
            return;

        long length;
        string sessionId;
        try
        {
            using (MemoryStream stream = new MemoryStream(payload))
            using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8, true))
            {
                length = reader.ReadInt64();
                sessionId = stream.Position < stream.Length ? reader.ReadString() : "";
                if (stream.Position != stream.Length)
                    throw new InvalidDataException("Unexpected world-begin payload data.");
            }
        }
        catch (Exception ex)
        {
            HostConsole.WriteLine("[!] Invalid world-begin packet: " + ex.Message);
            Clear();
            return;
        }

        string activeSessionId = MultiplayerSessionId.Get();
        if (!WorldTransferValidator.IsValidLength(length) ||
            string.IsNullOrWhiteSpace(sessionId) ||
            !string.Equals(sessionId, activeSessionId, StringComparison.Ordinal))
        {
            HostConsole.WriteLine("[!] Rejected campaign transfer for an invalid or different world session.");
            Clear();
            return;
        }

        lock (Sync)
        {
            if (_receiveStream != null)
                _receiveStream.Dispose();

            _receiveStream = new MemoryStream();
            _expectedLength = length;
            _receivedLength = 0;
            _receiving = true;
            _complete = false;
            _worldData = null;
            _receivingSessionId = sessionId;
            _receiveStartedUtc = DateTime.UtcNow;
        }

        MultiplayerWorldSyncState.Begin(length);
        WorldSynchronizationController.SetClientWorldReady(false);
        HostConsole.WriteLine("[*] Receiving authoritative host campaign (" + length + " bytes)...");
    }


    /*
     * ========================================================
     * WORLD CHUNK
     * ========================================================
     */

    public static void HandleWorldChunk(byte[] payload)
    {
        if (payload == null || payload.Length == 0)
            return;

        bool overflow = false;
        lock (Sync)
        {
            if (!_receiving || _receiveStream == null)
                return;

            long nextLength = _receivedLength + payload.Length;
            if (nextLength > _expectedLength)
            {
                overflow = true;
                _receiveStream.Dispose();
                _receiveStream = null;
                _receiving = false;
                _complete = false;
                _worldData = null;
                _expectedLength = 0;
                _receivedLength = 0;
                _receivingSessionId = "";
            }
            else
            {
                _receiveStream.Write(payload, 0, payload.Length);
                _receivedLength = nextLength;
            }
        }

        if (overflow)
        {
            MultiplayerWorldSyncState.Reset();
            HostConsole.WriteLine("[!] Campaign transfer exceeded its declared size.");
            return;
        }

        MultiplayerWorldSyncState.Add(payload.Length);
    }


    /*
     * ========================================================
     * WORLD COMPLETE
     * ========================================================
     */

    public static void HandleWorldComplete(byte[] payload)
    {
        string completedSessionId;
        long completedUtcTicks;
        try
        {
            using (MemoryStream stream = new MemoryStream(payload ?? Array.Empty<byte>()))
            using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8, true))
            {
                completedSessionId = reader.ReadString();
                completedUtcTicks = reader.ReadInt64();
                if (stream.Position != stream.Length)
                    throw new InvalidDataException("Unexpected world-complete payload data.");
            }
        }
        catch (Exception ex)
        {
            Clear();
            HostConsole.WriteLine("[!] Invalid campaign-complete packet: " + ex.Message);
            return;
        }

        string activeSessionId = MultiplayerSessionId.Get();
        string failure = null;
        long completedLength = 0;
        DateTime receiveStartedUtc = DateTime.MinValue;
        lock (Sync)
        {
            if (!_receiving || _receiveStream == null)
                return;

            if (string.IsNullOrWhiteSpace(completedSessionId) ||
                completedUtcTicks <= 0 ||
                !string.Equals(completedSessionId, activeSessionId, StringComparison.Ordinal) ||
                !string.Equals(completedSessionId, _receivingSessionId, StringComparison.Ordinal))
            {
                failure = "The completed campaign belongs to a different world session.";
            }
            else if (_receivedLength != _expectedLength)
            {
                failure = "Campaign transfer was incomplete (" + _receivedLength + "/" + _expectedLength + " bytes).";
            }

            if (failure != null)
            {
                _receiveStream.Dispose();
                _receiveStream = null;
                _receiving = false;
                _complete = false;
                _worldData = null;
                _expectedLength = 0;
                _receivedLength = 0;
                _receivingSessionId = "";
            }
            else
            {
                completedLength = _receivedLength;
                receiveStartedUtc = _receiveStartedUtc;
                _worldData = _receiveStream.ToArray();
                _receiveStream.Dispose();
                _receiveStream = null;
                _receiving = false;
                _complete = true;
                _receivingSessionId = "";
            }
        }

        if (failure != null)
        {
            MultiplayerWorldSyncState.Reset();
            HostConsole.WriteLine("[!] " + failure);
            return;
        }

        MultiplayerWorldSyncState.Complete();
        WorldSynchronizationController.SetClientWorldReady(true);

        double receiveSeconds = Math.Max(
            0.001,
            (DateTime.UtcNow - receiveStartedUtc).TotalSeconds
        );
        double receiveMiB = completedLength / (1024.0 * 1024.0);
        double receiveRate = receiveMiB / receiveSeconds;

        HostConsole.WriteLine(
            "[TRANSFER PERF] Guest received and assembled " +
            receiveMiB.ToString("F1") + " MiB in " +
            receiveSeconds.ToString("F2") + " s (" +
            receiveRate.ToString("F1") + " MiB/s)."
        );
        HostConsole.WriteLine("[+] Authoritative host campaign received and verified for this session.");
    }


    /*
     * ========================================================
     * FINISH CLIENT LOAD
     * ========================================================
     */

    public static byte[] FinishClientLoad()
    {
        byte[] world;

        lock (Sync)
        {
            if (!_complete || _worldData == null)
                return null;

            world = _worldData;
            _worldData = null;
            _complete = false;
        }

        /*
         * This is called by the Campaign/game thread after the
         * complete byte stream has been assembled.
         */
        string heroId =
            MultiplayerCampaignRebuildLayer.MpcSession.HostHeroId;
        string clanId =
            MultiplayerCampaignRebuildLayer.MpcSession.HostClanId;
        string partyId =
            MultiplayerCampaignRebuildLayer.MpcSession.HostPartyId;

        DateTime guestStageStartedUtc = DateTime.UtcNow;
        if (!MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer.BeginLoad(
                world,
                heroId,
                clanId,
                partyId))
        {
            HostConsole.WriteLine(
                "[!] The received host campaign could not be loaded; no receipt acknowledgement will be sent."
            );
            return null;
        }

        // Acknowledge only after the complete byte stream was verified,
        // written to the guest save slot, and registered by Bannerlord.
        DateTime receiptHashStartedUtc = DateTime.UtcNow;
        byte[] receipt = WorldTransferPacketBuilder.BuildReceiptAck(world);
        double receiptHashSeconds = (DateTime.UtcNow - receiptHashStartedUtc).TotalSeconds;
        double guestStageSeconds = (DateTime.UtcNow - guestStageStartedUtc).TotalSeconds;
        HostConsole.WriteLine(
            "[TRANSFER PERF] Guest save registration and receipt hash completed in " +
            guestStageSeconds.ToString("F2") + " s (receipt SHA-256: " +
            receiptHashSeconds.ToString("F2") + " s)."
        );
        return receipt;
    }


    public static byte[] GetReceivedWorld()
    {
        lock (Sync)
        {
            if (_worldData == null)
            {
                return null;
            }

            return (byte[])_worldData.Clone();
        }
    }


    public static void Clear()
    {
        lock (Sync)
        {
            if (_receiveStream != null)
            {
                try { _receiveStream.Dispose(); } catch { }
            }

            _receiveStream = null;
            _worldData = null;
            _expectedLength = 0;
            _receivedLength = 0;
            _receiving = false;
            _complete = false;
            _receivingSessionId = "";
            _receiveStartedUtc = DateTime.MinValue;
        }

        MultiplayerWorldSyncState.Reset();
        WorldSynchronizationController.Reset();
    }
}





















/*
 * ============================================================
 * EXISTING WORLD PROVIDER
 * ============================================================
 *
 * Adapter used so the multiplayer networking layer does not
 * directly depend on implementation details of the original
 * world-transfer code.
 * ============================================================
 */























// ============================================================
// WORLD SYNCHRONIZATION STATE
// ============================================================

public static class MultiplayerWorldSyncState
{
    private static readonly object Sync =
        new object();

    private static bool _receiving;

    private static bool _completed;

    private static long _expected;

    private static long _received;

    private static DateTime _startedUtc;

    public static bool Receiving
    {
        get
        {
            lock (Sync)
            {
                return _receiving;
            }
        }
    }

    public static bool Completed
    {
        get
        {
            lock (Sync)
            {
                return _completed;
            }
        }
    }

    public static long Expected
    {
        get
        {
            lock (Sync)
            {
                return _expected;
            }
        }
    }

    public static long Received
    {
        get
        {
            lock (Sync)
            {
                return _received;
            }
        }
    }

    public static void Begin(
        long expected)
    {
        if (expected <= 0)
        {
            return;
        }

        lock (Sync)
        {
            _receiving =
                true;

            _completed =
                false;

            _expected =
                expected;

            _received =
                0;

            _startedUtc =
                DateTime.UtcNow;
        }
    }

    public static void Add(
        int bytes)
    {
        if (bytes <= 0)
        {
            return;
        }

        lock (Sync)
        {
            _received +=
                bytes;

            if (
                _received >
                _expected)
            {
                _received =
                    _expected;
            }
        }
    }

    public static void Complete()
    {
        lock (Sync)
        {
            _receiving =
                false;

            _completed =
                true;

            _received =
                _expected;
        }
    }

    public static float Progress()
    {
        lock (Sync)
        {
            if (_expected <= 0)
            {
                return 0f;
            }

            return
                Math.Max(
                    0f,
                    Math.Min(
                        1f,
                        (float)_received /
                        _expected
                    )
                );
        }
    }

    public static void Reset()
    {
        lock (Sync)
        {
            _receiving =
                false;

            _completed =
                false;

            _expected =
                0;

            _received =
                0;

            _startedUtc =
                DateTime.MinValue;
        }
    }
}



















// ============================================================
// WORLD SYNCHRONIZATION CONTROLLER
// ============================================================

public static class WorldSynchronizationController
{
    private static readonly object Sync =
        new object();

    private static bool _hostWorldReady;

    private static bool _clientWorldReady;

    private static bool _clientJoined;

    private static DateTime _lastStateChange =
        DateTime.MinValue;

    public static bool HostWorldReady
    {
        get
        {
            lock (Sync)
            {
                return _hostWorldReady;
            }
        }
    }

    public static bool ClientWorldReady
    {
        get
        {
            lock (Sync)
            {
                return _clientWorldReady;
            }
        }
    }

    public static bool ClientJoined
    {
        get
        {
            lock (Sync)
            {
                return _clientJoined;
            }
        }
    }

    public static void SetHostWorldReady(
        bool value)
    {
        lock (Sync)
        {
            _hostWorldReady =
                value;

            _lastStateChange =
                DateTime.UtcNow;
        }
    }

    public static void SetClientWorldReady(
        bool value)
    {
        lock (Sync)
        {
            _clientWorldReady =
                value;

            _lastStateChange =
                DateTime.UtcNow;
        }
    }

    public static void SetClientJoined(
        bool value)
    {
        lock (Sync)
        {
            _clientJoined =
                value;

            _lastStateChange =
                DateTime.UtcNow;
        }
    }

    public static void Reset()
    {
        lock (Sync)
        {
            _hostWorldReady =
                false;

            _clientWorldReady =
                false;

            _clientJoined =
                false;

            _lastStateChange =
                DateTime.MinValue;
        }
    }
}





















// ============================================================
// WORLD TRANSFER VALIDATOR
// ============================================================

internal static class WorldTransferValidator
{
    public static bool IsValidLength(
        long length)
    {
        return
            length > 0 &&
            length <=
            512L * 1024L * 1024L;
    }

    public static bool IsValidChunk(
        byte[] chunk)
    {
        return
            chunk != null &&
            chunk.Length > 0 &&
            chunk.Length <=
            64 * 1024;
    }

    public static bool IsComplete(
        long received,
        long expected)
    {
        return
            expected > 0 &&
            received == expected;
    }
}





















// ============================================================
// WORLD TRANSFER RECEIVER
// ============================================================























// ============================================================
// WORLD TRANSFER SERVICE
// ============================================================























// ============================================================
// WORLD TRANSFER HOST SERVICE
// ============================================================

internal static class WorldTransferHostService
{
    // 256 KiB keeps packet overhead low while staying well below the
    // 4 MiB protocol packet limit and the client's 32-packet receive queue.
    private const int ChunkSize =
        256 * 1024;

    public static bool SendData(
        HostClientConnection client,
        byte[] world)
    {
        if (client == null || !client.IsConnected)
            throw new IOException("The guest TCP connection is not active.");

        if (world == null || world.Length == 0)
            throw new InvalidDataException("The host campaign save is empty.");

        if (!WorldTransferValidator.IsValidLength(world.LongLength))
            throw new InvalidDataException("The host campaign save exceeds the LAN transfer limit.");

        bool beginSent = client.Send(
            new NetworkMessageData(
                NetworkPacketType.WorldBegin,
                WorldTransferPacketBuilder.BuildBegin(world.LongLength)
            )
        );

        if (!beginSent)
            throw new IOException("The guest connection closed before the campaign transfer could begin.");

        DateTime sendStartedUtc = DateTime.UtcNow;
        int offset = 0;
        int chunkIndex = 0;
        while (offset < world.Length)
        {
            if (!client.IsConnected)
                throw new IOException("The guest disconnected after " + offset + " of " + world.Length + " bytes.");

            int count = Math.Min(ChunkSize, world.Length - offset);
            byte[] chunk = new byte[count];
            Buffer.BlockCopy(world, offset, chunk, 0, count);

            if (!client.Send(
                new NetworkMessageData(
                    NetworkPacketType.WorldChunk,
                    WorldTransferPacketBuilder.BuildChunk(chunk)
                )))
            {
                throw new IOException("TCP send failed at byte " + offset + " of " + world.Length + ".");
            }

            offset += count;
            chunkIndex++;
        }

        if (!client.IsConnected)
            throw new IOException("The guest disconnected before the campaign completion packet.");

        if (!client.Send(
            new NetworkMessageData(
                NetworkPacketType.WorldComplete,
                WorldTransferPacketBuilder.BuildComplete()
            )))
        {
            throw new IOException("TCP send failed while sending the campaign completion packet.");
        }

        double sendSeconds = Math.Max(
            0.001,
            (DateTime.UtcNow - sendStartedUtc).TotalSeconds
        );
        double sendMiB = offset / (1024.0 * 1024.0);

        HostConsole.WriteLine(
            "[TRANSFER PERF] Host wrote " + sendMiB.ToString("F1") +
            " MiB in " + sendSeconds.ToString("F2") +
            " s (" + (sendMiB / sendSeconds).ToString("F1") +
            " MiB/s; " + chunkIndex + " chunks)."
        );
        HostConsole.WriteLine(
            "[*] Campaign bytes written to TCP stream: " + offset +
            "/" + world.Length + ". Waiting for client receipt acknowledgement..."
        );

        return true;
    }

    

    
}





















// ============================================================
// WORLD READY HANDLER
// ============================================================

internal static class WorldReadyHandler
{
    public static void Handle()
    {
        WorldSynchronizationController
            .SetClientWorldReady(
                true
            );

        MultiplayerCampaignGameState
            .SetCampaignReady(
                Campaign.Current != null &&
                Hero.MainHero != null &&
                MobileParty.MainParty != null
            );

        MultiplayerSessionState
            .SetWorldReady(
                true
            );

        MultiplayerConnectionStatus
            .Set(
                MultiplayerConnectionState
                    .Ready
            );

        CampaignMessageFeed.Show(
            "Multiplayer Campaign world is ready."
        );
    }
}





















// ============================================================
// HOST WORLD STATE
// ============================================================

public sealed class HostWorldState
{
    public bool Available;

    public bool Sending;

    public bool Complete;

    public long Length;

    public long Sent;

    public DateTime StartedUtc;

    public DateTime CompletedUtc;

    public HostWorldState()
    {
        Available =
            false;

        Sending =
            false;

        Complete =
            false;

        Length =
            0;

        Sent =
            0;

        StartedUtc =
            DateTime.MinValue;

        CompletedUtc =
            DateTime.MinValue;
    }

    public float Progress
    {
        get
        {
            if (Length <= 0)
            {
                return 0f;
            }

            return
                Math.Max(
                    0f,
                    Math.Min(
                        1f,
                        (float)Sent /
                        Length
                    )
                );
        }
    }
}





















// ============================================================
// HOST WORLD STATE CONTROLLER
// ============================================================

public static class HostWorldStateController
{
    private static readonly object Sync =
        new object();

    private static HostWorldState _state =
        new HostWorldState();

    public static HostWorldState State
    {
        get
        {
            lock (Sync)
            {
                return _state;
            }
        }
    }

    public static void Begin(
        long length)
    {
        lock (Sync)
        {
            _state =
                new HostWorldState
                {
                    Available =
                        length > 0,

                    Sending =
                        true,

                    Complete =
                        false,

                    Length =
                        Math.Max(
                            0,
                            length
                        ),

                    Sent =
                        0,

                    StartedUtc =
                        DateTime.UtcNow
                };
        }
    }

    public static void AddSent(
        int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        lock (Sync)
        {
            _state.Sent +=
                amount;

            if (
                _state.Sent >
                _state.Length)
            {
                _state.Sent =
                    _state.Length;
            }
        }
    }

    public static void Complete()
    {
        lock (Sync)
        {
            _state.Sending =
                false;

            _state.Complete =
                true;

            _state.Sent =
                _state.Length;

            _state.CompletedUtc =
                DateTime.UtcNow;
        }
    }

    public static void Reset()
    {
        lock (Sync)
        {
            _state =
                new HostWorldState();
        }
    }
}


namespace MultiplayerCampaignRebuildLayer
{

    internal static class WorldRevisionState
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, PlayerSyncState> Players =
            new Dictionary<string, PlayerSyncState>();
        private static readonly Dictionary<string, PlayerSyncState> Parties =
            new Dictionary<string, PlayerSyncState>();
        private static long Sequence;

        public static long NextSequence()
        {
            lock (Sync) { return ++Sequence; }
        }

        public static bool AcceptPlayer(PlayerSyncState state)
        {
            if (state == null || string.IsNullOrWhiteSpace(state.Id))
                return false;

            lock (Sync)
            {
                PlayerSyncState old;
                if (Players.TryGetValue(state.Id, out old))
                {
                    if (state.Revision < old.Revision ||
                        (state.Revision == old.Revision && state.Sequence <= old.Sequence))
                        return false;
                }

                Players[state.Id] = state;
                return true;
            }
        }

        public static PlayerSyncState[] SnapshotPlayers()
        {
            lock (Sync)
            {
                PlayerSyncState[] result = new PlayerSyncState[Players.Count];
                int i = 0;
                foreach (PlayerSyncState state in Players.Values)
                    result[i++] = state;
                return result;
            }
        }

        public static void AcceptParty(PlayerSyncState state)
        {
            if (state == null || string.IsNullOrWhiteSpace(state.Id))
                return;

            lock (Sync)
            {
                PlayerSyncState old;
                if (Parties.TryGetValue(state.Id, out old) &&
                    (state.Revision < old.Revision ||
                     (state.Revision == old.Revision && state.Sequence <= old.Sequence)))
                    return;

                Parties[state.Id] = state;
            }
        }

        public static PlayerSyncState[] SnapshotParties()
        {
            lock (Sync)
            {
                PlayerSyncState[] result = new PlayerSyncState[Parties.Count];
                int i = 0;
                foreach (PlayerSyncState state in Parties.Values)
                    result[i++] = state;
                return result;
            }
        }

        public static void Remove(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return;

            lock (Sync)
            {
                Players.Remove(id);
                Parties.Remove(id);
            }
        }

        public static void Clear()
        {
            lock (Sync)
            {
                Players.Clear();
                Parties.Clear();
                Sequence = 0;
            }
        }
    }

// ============================================================
}

namespace MultiplayerCampaignRebuildLayer
{
    internal static class MpcSaveFilePath
    {
        private static string GetSaveRoot()
        {
            // FilePaths.SavePath can resolve to the Native subfolder itself.
            // Normalize it to the Game Saves root before searching child folders.
            try
            {
                string resolved = FilePaths.SavePath.Path;
                if (!string.IsNullOrWhiteSpace(resolved))
                {
                    string fullPath = Path.GetFullPath(resolved);
                    string leaf = Path.GetFileName(
                        fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    );
                    if (string.Equals(leaf, "Native", StringComparison.OrdinalIgnoreCase))
                    {
                        DirectoryInfo parent = Directory.GetParent(fullPath);
                        if (parent != null)
                            return parent.FullName;
                    }

                    return fullPath;
                }
            }
            catch
            {
            }

            string personal = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
            if (string.IsNullOrWhiteSpace(personal))
                throw new InvalidOperationException("Bannerlord's save directory could not be resolved.");

            return Path.Combine(personal, "Mount and Blade II Bannerlord", "Game Saves");
        }

        public static string BuildPath(string saveName)
        {
            if (string.IsNullOrWhiteSpace(saveName))
                throw new ArgumentException("A save name is required.", "saveName");

            string root = GetSaveRoot();
            string directory = ResolveWriteDirectory(root);
            Directory.CreateDirectory(directory);
            return Path.Combine(directory, saveName + ".sav");
        }

        public static string FindExistingPath(string saveName)
        {
            if (string.IsNullOrWhiteSpace(saveName))
                return null;

            string root = GetSaveRoot();
            if (!Directory.Exists(root))
                return null;

            string fileName = saveName + ".sav";
            string nativePath = Path.Combine(root, "Native", fileName);
            if (File.Exists(nativePath))
                return nativePath;

            string rootPath = Path.Combine(root, fileName);
            if (File.Exists(rootPath))
                return rootPath;

            try
            {
                string[] matches = Directory.GetFiles(root, fileName, SearchOption.AllDirectories);
                if (matches.Length == 1)
                    return matches[0];

                string latestPath = null;
                DateTime latestWrite = DateTime.MinValue;
                for (int i = 0; i < matches.Length; i++)
                {
                    DateTime writeTime = File.GetLastWriteTimeUtc(matches[i]);
                    if (writeTime > latestWrite)
                    {
                        latestWrite = writeTime;
                        latestPath = matches[i];
                    }
                }

                return latestPath;
            }
            catch
            {
                return null;
            }
        }

        private static string ResolveWriteDirectory(string root)
        {
            string nativeDirectory = Path.Combine(root, "Native");
            if (Directory.Exists(nativeDirectory))
            {
                try
                {
                    if (Directory.GetFiles(nativeDirectory, "*.sav", SearchOption.TopDirectoryOnly).Length > 0)
                        return nativeDirectory;
                }
                catch
                {
                }
            }

            if (Directory.Exists(root))
            {
                try
                {
                    if (Directory.GetFiles(root, "*.sav", SearchOption.TopDirectoryOnly).Length > 0)
                        return root;

                    string[] saves = Directory.GetFiles(root, "*.sav", SearchOption.AllDirectories);
                    string latestDirectory = null;
                    DateTime latestWrite = DateTime.MinValue;
                    for (int i = 0; i < saves.Length; i++)
                    {
                        DateTime writeTime = File.GetLastWriteTimeUtc(saves[i]);
                        if (writeTime > latestWrite)
                        {
                            latestWrite = writeTime;
                            latestDirectory = Path.GetDirectoryName(saves[i]);
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(latestDirectory))
                        return latestDirectory;
                }
                catch
                {
                }
            }

            return nativeDirectory;
        }
    }

    internal static class MpcHostCampaignSaveTransfer
    {
        private const string SaveNamePrefix = "mcc_h_";

        private static readonly object Sync = new object();
        private static string _saveName;
        private static string _savePath;
        private static DateTime _lastFallbackPathSearchUtc = DateTime.MinValue;
        private static HostClientConnection _client;
        private static Action<string> _onError;
        private static DateTime _startedUtc;
        private static bool _active;
        private static bool _callbackCompleted;
        private static bool _callbackFailed;
        private static string _callbackError;

        private static string BuildSavePath(string saveName)
        {
            return MpcSaveFilePath.BuildPath(saveName);
        }

        public static void Begin(
            HostClientConnection client,
            Action<string> onError)
        {
            if (client == null || !client.IsConnected)
                return;

            string saveName = SaveNamePrefix + Guid.NewGuid().ToString("N");

            lock (Sync)
            {
                if (_active)
                {
                    onError?.Invoke("Another host campaign save is already being prepared.");
                    return;
                }

                _active = true;
                _client = client;
                _onError = onError;
                _saveName = saveName;
                _savePath = null;
                _lastFallbackPathSearchUtc = DateTime.MinValue;
                _startedUtc = DateTime.UtcNow;
                _callbackCompleted = false;
                _callbackFailed = false;
                _callbackError = null;
            }

            try
            {
                string savePath = BuildSavePath(saveName);
                lock (Sync)
                {
                    if (_active && string.Equals(_saveName, saveName, StringComparison.Ordinal))
                        _savePath = savePath;
                }

                string directory = Path.GetDirectoryName(savePath);
                if (string.IsNullOrWhiteSpace(directory))
                    throw new InvalidOperationException("The Bannerlord save folder could not be resolved.");

                Directory.CreateDirectory(directory);

                _startedUtc = DateTime.UtcNow;
                CampaignEventDispatcher.Instance.OnBeforeSave();

                MBSaveLoad.SaveAsCurrentGame(
                    Campaign.Current.SaveHandler.GetSaveMetaData(),
                    saveName,
                    result =>
                    {
                        lock (Sync)
                        {
                            if (!_active ||
                                !string.Equals(_saveName, saveName, StringComparison.Ordinal))
                                return;

                            _callbackCompleted = true;
                            _callbackFailed = (int)result.Item1 != 0;
                            _callbackError = result.Item2;
                        }
                    }
                );

                HostConsole.WriteLine(
                    "[*] Saving authoritative campaign for LAN guest transfer..."
                );
            }
            catch (Exception ex)
            {
                FinishWithError("Could not start the host campaign save: " + ex.Message);
            }
        }

        public static void Tick(float dt)
        {
            HostClientConnection client;
            bool callbackCompleted;
            bool callbackFailed;
            string callbackError;
            string saveName;
            string savePath;
            DateTime lastFallbackPathSearchUtc;

            lock (Sync)
            {
                if (!_active)
                    return;

                client = _client;
                callbackCompleted = _callbackCompleted;
                callbackFailed = _callbackFailed;
                callbackError = _callbackError;
                saveName = _saveName;
                savePath = _savePath;
                lastFallbackPathSearchUtc = _lastFallbackPathSearchUtc;
            }

            if (string.IsNullOrWhiteSpace(saveName))
            {
                FinishWithError("The host campaign save transaction lost its unique save name.");
                return;
            }

            if (client == null || !client.IsConnected)
            {
                FinishWithError("The joining player disconnected while the host save was being prepared.");
                return;
            }

            if ((DateTime.UtcNow - _startedUtc).TotalSeconds > 90.0)
            {
                FinishWithError("Saving the host campaign timed out.");
                return;
            }

            if (!callbackCompleted)
                return;

            if (callbackFailed)
            {
                FinishWithError(
                    "Bannerlord reported a save failure: " +
                    (string.IsNullOrWhiteSpace(callbackError) ? "unknown error" : callbackError)
                );
                return;
            }

            if (string.IsNullOrWhiteSpace(savePath))
                savePath = BuildSavePath(saveName);

            // The common case is a direct file hit. Only perform the recursive
            // fallback search after the save callback, at most once every 2 s.
            if (!File.Exists(savePath))
            {
                DateTime now = DateTime.UtcNow;
                if ((now - lastFallbackPathSearchUtc).TotalSeconds < 2.0)
                    return;

                lock (Sync)
                    _lastFallbackPathSearchUtc = now;

                string discoveredPath = MpcSaveFilePath.FindExistingPath(saveName);
                if (string.IsNullOrWhiteSpace(discoveredPath))
                    return;

                savePath = discoveredPath;
                lock (Sync)
                {
                    if (_active && string.Equals(_saveName, saveName, StringComparison.Ordinal))
                        _savePath = discoveredPath;
                }
            }

            try
            {
                if (!File.Exists(savePath))
                    return;

                FileInfo info = new FileInfo(savePath);
                if (info.Length <= 0 ||
                    info.LastWriteTimeUtc < _startedUtc.AddSeconds(-1))
                    return;

                byte[] bytes = File.ReadAllBytes(savePath);
                if (bytes == null || bytes.Length == 0)
                    return;

                double saveSeconds = Math.Max(
                    0.001,
                    (DateTime.UtcNow - _startedUtc).TotalSeconds
                );
                HostConsole.WriteLine(
                    "[TRANSFER PERF] Host campaign save became available and was read in " +
                    saveSeconds.ToString("F2") + " s (" +
                    (bytes.Length / (1024.0 * 1024.0)).ToString("F1") + " MiB)."
                );
                HostConsole.WriteLine(
                    "[*] Host campaign save ready (" +
                    bytes.Length.ToString() +
                    " bytes). Sending to guest..."
                );

                lock (Sync)
                {
                    _active = false;
                    _client = null;
                    _onError = null;
                    _callbackCompleted = false;
                    _saveName = null;
                    _savePath = null;
                    _lastFallbackPathSearchUtc = DateTime.MinValue;
                }

                // Keep the unique save file: Bannerlord may retain it as the active save target.
                _ = SendToGuestAsync(client, bytes);
            }
            catch (IOException)
            {
                // Bannerlord may still have the file open for a short time.
            }
            catch (Exception ex)
            {
                FinishWithError("Could not read the completed host save: " + ex.Message);
            }
        }

        private static async Task SendToGuestAsync(
            HostClientConnection client,
            byte[] bytes)
        {
            try
            {
                string sessionId = MultiplayerSessionId.Get();

                DateTime hashStartedUtc = DateTime.UtcNow;
                string expectedHash = await Task.Run(
                    () => WorldTransferPacketBuilder.ComputeSha256(bytes)
                ).ConfigureAwait(false);
                double hashSeconds = (DateTime.UtcNow - hashStartedUtc).TotalSeconds;
                HostConsole.WriteLine(
                    "[TRANSFER PERF] Host save SHA-256 completed in " +
                    hashSeconds.ToString("F2") + " s."
                );

                bool streamWritten = await Task.Run(
                    () => WorldTransferHostService.SendData(client, bytes)
                ).ConfigureAwait(false);
                if (!streamWritten)
                    throw new IOException("The campaign data could not be written to the guest TCP stream.");

                Task<byte[]> acknowledgementTask = client.CampaignTransferAck;
                Task timeoutTask = Task.Delay(TimeSpan.FromSeconds(45));
                Task completedTask = await Task.WhenAny(
                    (Task)acknowledgementTask,
                    timeoutTask
                );

                if (!object.ReferenceEquals(completedTask, acknowledgementTask))
                    throw new TimeoutException("No client receipt acknowledgement arrived within 45 seconds.");

                byte[] acknowledgement = await acknowledgementTask;
                string validationError;
                if (!WorldTransferPacketBuilder.ValidateReceiptAck(
                    acknowledgement,
                    sessionId,
                    bytes.LongLength,
                    expectedHash,
                    out validationError))
                {
                    throw new InvalidDataException(validationError ?? "The client receipt acknowledgement was invalid.");
                }

                HostConsole.WriteLine(
                    "[+] Client confirmed the complete campaign transfer (" +
                    bytes.Length + " bytes); SHA-256 matches the host save."
                );
            }
            catch (Exception ex)
            {
                HostConsole.WriteLine(
                    "[!] Campaign data was sent, but client receipt was not confirmed: " + ex.Message
                );

                try
                {
                    if (client != null && client.IsConnected)
                        client.SendError("Campaign receipt was not confirmed: " + ex.Message);
                }
                catch
                {
                }
            }
        }

        private static void FinishWithError(string message)
        {
            Action<string> callback;
            lock (Sync)
            {
                if (!_active)
                    return;

                _active = false;
                _callbackCompleted = false;
                _client = null;
                callback = _onError;
                _onError = null;
                _saveName = null;
            }

            HostConsole.WriteLine("[!] " + message);
            callback?.Invoke(message);
        }
    }

    internal static class MpcClientCampaignTransfer
    {
        private enum LoadPhase
        {
            Idle,
            EndingCampaign,
            WaitingForMenu,
            WaitingForCampaign,
            BindingPlayer
        }

        private const string ClientSaveNamePrefix = "mcc_g_";
        private static readonly object Sync = new object();
        private static string _clientSaveName;
        private static LoadPhase _phase;
        private static DateTime _phaseStartedUtc;
        private static float _menuStableSeconds;
        private static string _heroId;
        private static string _clanId;
        private static string _partyId;
        private static string _lastError;
        private static bool _endGameRequested;
        private static Game _sourceGame;
        private static bool _transferredClientSessionActive;
        private static DateTime _campaignLoadStartedUtc;
        private static float _returnedToMenuStableSeconds;
        private static bool _returnedToMenuReported;

        internal static bool IsTransferPending
        {
            get
            {
                lock (Sync)
                    return _phase != LoadPhase.Idle;
            }
        }

        public static bool ShouldPreserveConnectionOnGameEnd(Game game)
        {
            lock (Sync)
            {
                bool isSourceGame = _sourceGame != null && ReferenceEquals(_sourceGame, game);
                return _phase != LoadPhase.Idle || isSourceGame;
            }
        }

        public static bool ShouldPreserveConnectionOnSubModuleUnload()
        {
            lock (Sync)
            {
                // The module can unload while Bannerlord swaps the source Game
                // for the newly loaded host campaign. The transfer phase may
                // already be complete, but the multiplayer TCP session is live.
                return _phase != LoadPhase.Idle || _transferredClientSessionActive;
            }
        }

        public static void MarkTransferredSessionEnded()
        {
            lock (Sync)
            {
                _transferredClientSessionActive = false;
                _sourceGame = null;
            }
        }

        private static string BuildSavePath(string saveName)
        {
            return MpcSaveFilePath.BuildPath(saveName);
        }

        public static bool BeginLoad(
            byte[] saveBytes,
            string heroId,
            string clanId,
            string partyId)
        {
            if (saveBytes == null || saveBytes.Length == 0 ||
                string.IsNullOrWhiteSpace(heroId) ||
                string.IsNullOrWhiteSpace(clanId) ||
                string.IsNullOrWhiteSpace(partyId))
            {
                HostConsole.WriteLine("[!] Host transfer is missing save data or player entity IDs.");
                return false;
            }

            string clientSaveName = ClientSaveNamePrefix + Guid.NewGuid().ToString("N");

            lock (Sync)
            {
                if (_phase != LoadPhase.Idle)
                    return false;

                _sourceGame = Game.Current;
                _transferredClientSessionActive = false;

                try
                {
                    string clientSavePath = BuildSavePath(clientSaveName);
                    string directory = Path.GetDirectoryName(clientSavePath);
                    if (string.IsNullOrWhiteSpace(directory))
                        throw new InvalidOperationException("The Bannerlord save folder could not be resolved.");

                    Directory.CreateDirectory(directory);
                    DateTime guestWriteStartedUtc = DateTime.UtcNow;
                    File.WriteAllBytes(clientSavePath, saveBytes);
                    double guestWriteSeconds = (DateTime.UtcNow - guestWriteStartedUtc).TotalSeconds;
                    HostConsole.WriteLine(
                        "[TRANSFER PERF] Guest wrote " +
                        (saveBytes.Length / (1024.0 * 1024.0)).ToString("F1") +
                        " MiB to its save folder in " +
                        guestWriteSeconds.ToString("F2") + " s."
                    );

                    if (!MBSaveLoad.IsSaveGameFileExists(clientSaveName))
                        throw new InvalidOperationException("Bannerlord did not register the received campaign save.");

                    _clientSaveName = clientSaveName;
                    _heroId = heroId;
                    _clanId = clanId;
                    _partyId = partyId;
                    _lastError = null;
                    _endGameRequested = false;
                    _phase = Campaign.Current != null || Game.Current != null
                        ? LoadPhase.EndingCampaign
                        : LoadPhase.WaitingForMenu;
                    _phaseStartedUtc = DateTime.UtcNow;
                    _menuStableSeconds = 0f;
                    _campaignLoadStartedUtc = DateTime.MinValue;
                    _returnedToMenuStableSeconds = 0f;
                    _returnedToMenuReported = false;
                    MpcSandboxLoadDiagnostics.Reset();
                    MpcSandboxLoadDiagnostics.Record(
                        "TRANSFER: BeginLoad accepted. SaveBytes=" + saveBytes.Length +
                        ", Hero=" + heroId + ", Clan=" + clanId + ", Party=" + partyId +
                        ", InitialPhase=" + _phase
                    );

                    MultiplayerCampaignSubModule.BeginTransferredWorldLoad();
                }
                catch (Exception ex)
                {
                    _lastError = ex.Message;
                    _sourceGame = null;
                    HostConsole.WriteLine("[!] Could not write the received campaign save: " + ex.Message);
                    return false;
                }
            }

            HostConsole.WriteLine(
                "[*] Host campaign received. Scheduling a safe transition to the main menu..."
            );
            return true;
        }

        public static void Cancel()
        {
            lock (Sync)
            {
                _phase = LoadPhase.Idle;
                _sourceGame = null;
                _transferredClientSessionActive = false;
                _heroId = "";
                _clanId = "";
                _partyId = "";
                _lastError = null;
                _menuStableSeconds = 0f;
                _clientSaveName = null;
                _endGameRequested = false;
                _campaignLoadStartedUtc = DateTime.MinValue;
                _returnedToMenuStableSeconds = 0f;
                _returnedToMenuReported = false;
            }

            MultiplayerCampaignSubModule.EndTransferredWorldLoad();
        }

        public static void Tick(float dt)
        {
            try
            {
                TickCore(dt);
            }
            catch (Exception ex)
            {
                // Unexpected transfer exceptions must not escape Bannerlord's application tick.
                try
                {
                    Fail(
                        "Unexpected client campaign-transfer exception:" +
                        Environment.NewLine + ex
                    );
                }
                catch (Exception cleanupError)
                {
                    HostConsole.WriteLine(
                        "[!] Transfer failure cleanup also failed:" +
                        Environment.NewLine + cleanupError
                    );
                }
            }
        }

        private static void TickCore(float dt)
        {
            LoadPhase phase;
            lock (Sync)
                phase = _phase;

            if (phase == LoadPhase.Idle)
                return;

            MultiplayerNetworkClient networkClient =
                MultiplayerNetworkClient.Instance;

            if (networkClient == null || !networkClient.IsConnected)
            {
                bool endGameWasRequested;
                lock (Sync)
                    endGameWasRequested = _endGameRequested;

                Fail("The host disconnected before the campaign transfer finished.");
                if (!endGameWasRequested &&
                    (Campaign.Current != null || Game.Current != null))
                {
                    try { MBGameManager.EndGame(); } catch { }
                }
                return;
            }

            if ((DateTime.UtcNow - _phaseStartedUtc).TotalSeconds > 600.0)
            {
                Fail(
                    "The host campaign did not finish loading within ten minutes (stage: " +
                    phase.ToString() + ")."
                );
                return;
            }

            if (phase == LoadPhase.EndingCampaign)
            {
                bool requestEndGame = false;
                lock (Sync)
                {
                    if (_phase != LoadPhase.EndingCampaign)
                        return;

                    if (!_endGameRequested)
                    {
                        _endGameRequested = true;
                        requestEndGame = true;
                    }
                }

                try
                {
                    if (requestEndGame &&
                        (Game.Current != null || Campaign.Current != null))
                    {
                        HostConsole.WriteLine(
                            "[*] Requesting asynchronous campaign shutdown; waiting for the game manager to finish..."
                        );
                        MpcSandboxLoadDiagnostics.Record("TRANSFER: Calling MBGameManager.EndGame for source campaign.");
                        MBGameManager.EndGame();
                        MpcSandboxLoadDiagnostics.Record("TRANSFER: MBGameManager.EndGame returned.");
                    }

                    if (MpcNativeCharacterCreationFix.IsAtStableMainMenu())
                    {
                        lock (Sync)
                        {
                            if (_phase == LoadPhase.EndingCampaign)
                            {
                                _phase = LoadPhase.WaitingForMenu;
                                _phaseStartedUtc = DateTime.UtcNow;
                                _menuStableSeconds = 0f;
                                _endGameRequested = false;
                            }
                        }

                        HostConsole.WriteLine(
                            "[+] Campaign shutdown completed; main menu is stable."
                        );
                    }
                }
                catch (Exception ex)
                {
                    Fail("Could not close the local campaign safely: " + ex.Message);
                }

                return;
            }

            if (phase == LoadPhase.WaitingForMenu)
            {
                if (!IsAtMainMenu())
                {
                    _menuStableSeconds = 0f;
                    return;
                }

                _menuStableSeconds += Math.Max(0f, Math.Min(0.5f, dt));
                if (_menuStableSeconds < 1f)
                    return;

                try
                {
                    string clientSaveName;
                    lock (Sync)
                        clientSaveName = _clientSaveName;

                    if (string.IsNullOrWhiteSpace(clientSaveName))
                        throw new InvalidOperationException("The received campaign save name is missing.");

                    MpcSandboxLoadDiagnostics.Record("TRANSFER: Calling MBSaveLoad.LoadSaveGameData for " + clientSaveName + ".");
                    LoadResult result = MBSaveLoad.LoadSaveGameData(clientSaveName);
                    if (result == null || !result.Successful)
                        throw new InvalidOperationException("The transferred host campaign save could not be loaded.");
                    MpcSandboxLoadDiagnostics.Record("TRANSFER: LoadSaveGameData succeeded. ResultType=" + result.GetType().FullName);

                    // Match the already-working local MCC load path exactly:
                    // construct the saved-game manager, close the MPC overlay, then
                    // hand the LoadResult directly to Bannerlord's game-state loader.
                    // Do not call MBSaveLoad.OnStartGame here: LoadHostCampaign uses
                    // this same LoadSaveGameData -> SandBoxGameManager -> StartNewGame
                    // sequence successfully without that extra lifecycle call.
                    MpcSandboxLoadDiagnostics.Record("TRANSFER: Constructing SandBoxGameManager.");
                    SandBoxGameManager sandboxManager = new SandBoxGameManager(result);
                    MpcSandboxLoadDiagnostics.Record("TRANSFER: SandBoxGameManager constructed.");

                    try
                    {
                        ScreenManager.PopScreen();
                        HostConsole.WriteLine("[*] Closed the Multiplayer Campaign screen before starting the host save.");
                    }
                    catch (Exception screenError)
                    {
                        HostConsole.WriteLine("[!] Could not close the Multiplayer Campaign screen: " + screenError.Message);
                    }

                    lock (Sync)
                    {
                        _phase = LoadPhase.WaitingForCampaign;
                        _phaseStartedUtc = DateTime.UtcNow;
                        _campaignLoadStartedUtc = DateTime.UtcNow;
                        _returnedToMenuStableSeconds = 0f;
                        _returnedToMenuReported = false;
                    }

                    HostConsole.WriteLine("[*] Starting the received host campaign...");
                    MpcSandboxLoadDiagnostics.Record("TRANSFER: Calling MBGameManager.StartNewGame.");
                    MBGameManager.StartNewGame(sandboxManager);
                    MpcSandboxLoadDiagnostics.Record("TRANSFER: MBGameManager.StartNewGame returned.");
                }
                catch (Exception ex)
                {
                    Fail("Could not start the received host campaign: " + ex.Message);
                }

                return;
            }

            if (phase == LoadPhase.WaitingForCampaign ||
                phase == LoadPhase.BindingPlayer)
            {
                if (phase == LoadPhase.WaitingForCampaign && Campaign.Current == null)
                {
                    bool stableMainMenu = MpcNativeCharacterCreationFix.IsAtStableMainMenu();
                    bool loadHasHadTimeToStart = _campaignLoadStartedUtc != DateTime.MinValue &&
                        (DateTime.UtcNow - _campaignLoadStartedUtc).TotalSeconds >= 3.0;

                    if (stableMainMenu && loadHasHadTimeToStart)
                    {
                        _returnedToMenuStableSeconds += Math.Max(0f, Math.Min(0.5f, dt));
                        if (_returnedToMenuStableSeconds >= 1.0f && !_returnedToMenuReported)
                        {
                            _returnedToMenuReported = true;
                            MultiplayerNetworkClient currentClient = MultiplayerNetworkClient.Instance;
                            HostConsole.WriteLine(
                                "[!] [LOAD TRACE] Bannerlord returned to the stable Main Menu before Campaign initialization completed. " +
                                "TCP=" + (currentClient != null && currentClient.IsConnected) +
                                ", Game=" + (Game.Current == null ? "null" : Game.Current.GetType().Name) +
                                ", Manager=" + (MBGameManager.Current == null ? "null" : MBGameManager.Current.GetType().Name)
                            );
                        }
                    }
                    else
                    {
                        _returnedToMenuStableSeconds = 0f;
                    }
                }

                if (Campaign.Current == null || Hero.MainHero == null ||
                    MobileParty.MainParty == null)
                    return;

                lock (Sync)
                    _phase = LoadPhase.BindingPlayer;

                TryBindGuestHero();
            }
        }

        private static bool IsAtMainMenu()
        {
            return MpcNativeCharacterCreationFix.IsAtStableMainMenu();
        }

        private static void TryBindGuestHero()
        {
            string heroId;
            string clanId;
            string partyId;

            lock (Sync)
            {
                heroId = _heroId;
                clanId = _clanId;
                partyId = _partyId;
            }

            MpcSandboxLoadDiagnostics.Record("BIND: Looking up guest Hero and Clan.");
            Hero hero = Hero.Find(heroId);
            Clan clan = Clan.FindFirst(c => c != null && c.StringId == clanId);
            MobileParty party = null;

            if (hero == null || clan == null)
                return;

            if (hero.IsPrisoner)
            {
                Fail("The joining player's hero is a prisoner in the host campaign.");
                return;
            }

            if (hero.Clan != clan || clan.Leader != hero ||
                hero.PartyBelongedTo == null ||
                hero.PartyBelongedTo.LeaderHero != hero)
            {
                Fail("The transferred campaign does not contain a valid hero, clan and party binding.");
                return;
            }

            party = hero.PartyBelongedTo;
            if (!string.IsNullOrWhiteSpace(partyId) &&
                !string.Equals(party.StringId, partyId, StringComparison.Ordinal))
            {
                Fail("The transferred campaign's player party ID does not match the host session.");
                return;
            }

            string hostPartyId = MpcSession.RemoteHostPartyId;
            MobileParty hostParty = null;
            if (!string.IsNullOrWhiteSpace(hostPartyId))
            {
                foreach (MobileParty candidate in MobileParty.All)
                {
                    if (candidate != null &&
                        string.Equals(candidate.StringId, hostPartyId, StringComparison.Ordinal))
                    {
                        hostParty = candidate;
                        break;
                    }
                }
            }

            if (hostParty == null || !hostParty.IsActive || hostParty == party)
            {
                Fail("The transferred campaign does not contain the host's distinct authoritative party. The local MCC save cannot be used as a substitute.");
                return;
            }

            try
            {
                // A transferred hero can be present in the save while still carrying a non-active state.
                // Match NativeCoop: activate it before switching the local player-character pointer.
                MpcSandboxLoadDiagnostics.Record("BIND: Calling ActivateHero for " + hero.StringId + ".");
                MpcHostPlayerEntityFactory.ActivateHero(hero);
                MpcSandboxLoadDiagnostics.Record("BIND: ActivateHero returned. Calling ChangePlayerCharacterAction.Apply.");
                ChangePlayerCharacterAction.Apply(hero);
                MpcSandboxLoadDiagnostics.Record("BIND: ChangePlayerCharacterAction.Apply returned.");

                // ChangePlayerCharacterAction can adjust the faction during rebinding.
                // The saved guest clan remains the authoritative identity.
                if (hero.Clan != clan)
                    hero.Clan = clan;

                MethodInfo setter = AccessTools.PropertySetter(
                    typeof(Campaign),
                    "PlayerDefaultFaction"
                );

                if (setter != null)
                    setter.Invoke(Campaign.Current, new object[] { clan });

                if (hero.Clan != clan)
                    throw new InvalidOperationException("The joining Hero was moved out of its saved Clan during binding.");

                if (Hero.MainHero != hero || MobileParty.MainParty != party)
                    throw new InvalidOperationException("Bannerlord did not switch to the joining player's campaign character.");

                hostParty.IsVisible = true;
                party.IsVisible = true;
                if (hostParty.Party != null)
                    hostParty.Party.SetVisualAsDirty();
                if (party.Party != null)
                    party.Party.SetVisualAsDirty();

                /*
                 * The host owns the campaign simulation. Keep the guest
                 * world paused locally; MpcNetworkRuntime writes exact
                 * host campaign ticks and mirrors party/world snapshots.
                 */
                Campaign.Current.TimeControlMode =
                    (CampaignTimeControlMode)0;
                Campaign.Current.SetTimeControlModeLock(true);

                MpcSession.SetRemoteEntities(heroId, clanId, partyId);
                MpcSession.SelectOrCreateIdentityFromCurrentPlayer();
                LocalPlayerState.SetDisplayName(
                    hero.Name != null ? hero.Name.ToString() : MpcSession.Name
                );

                MultiplayerSessionState.StartClient();
                MultiplayerSessionState.SetWorldReady(true);
                MultiplayerConnectionStatus.Set(MultiplayerConnectionState.Ready);

                MultiplayerNetworkClient.Instance.MarkWorldLoaded();
                MultiplayerNetworkClient.Instance.SendPlayerReady();

                HostConsole.WriteLine(
                    "[+] Shared Campaign bound. HostParty=" + hostParty.StringId +
                    ", GuestParty=" + party.StringId +
                    ", CampaignTicks=" + MpcCampaignTimeAccess.GetTicks()
                );

                MultiplayerCampaignSubModule.EndTransferredWorldLoad();

                lock (Sync)
                {
                    // Transfer is complete, but the guest's multiplayer
                    // session now belongs to the live campaign, not the loader.
                    _sourceGame = null;
                    _transferredClientSessionActive = true;
                    _phase = LoadPhase.Idle;
                    _heroId = "";
                    _clanId = "";
                    _partyId = "";
                    _clientSaveName = null;
                    _endGameRequested = false;
                }

                HostConsole.WriteLine(
                    "[*] Bound to real host campaign entities: hero=" +
                    hero.StringId + ", clan=" + clan.StringId +
                    ", party=" + party.StringId
                );

                CampaignMessageFeed.Show(
                    "Joined the host campaign as " +
                    (hero.Name != null ? hero.Name.ToString() : "Player") + "."
                );
            }
            catch (Exception ex)
            {
                Fail("Could not bind the local player to the host's real campaign character: " + ex.Message);
            }
        }

        private static void Fail(string message)
        {
            LoadPhase failedPhase;
            lock (Sync)
            {
                failedPhase = _phase;
                _phase = LoadPhase.Idle;
                _sourceGame = null;
                _transferredClientSessionActive = false;
                _heroId = "";
                _clanId = "";
                _partyId = "";
                _clientSaveName = null;
                _endGameRequested = false;
            }

            MpcSandboxLoadDiagnostics.Record("TRANSFER: Failed in phase " + failedPhase + ": " + message);
            HostConsole.WriteLine("[!] Transfer failed in phase " + failedPhase + ": " + message);
            try
            {
                CampaignMessageFeed.Show(message);
            }
            catch (Exception feedError)
            {
                HostConsole.WriteLine("[!] Could not display transfer failure message: " + feedError);
            }

            try
            {
                MultiplayerCampaignSubModule.EndTransferredWorldLoad();
            }
            catch (Exception stateError)
            {
                HostConsole.WriteLine("[!] Could not clear transferred-world state: " + stateError);
            }

            try
            {
                MultiplayerNetworkClient.Instance.Disconnect();
            }
            catch (Exception disconnectError)
            {
                HostConsole.WriteLine("[!] Could not disconnect after transfer failure: " + disconnectError);
            }
        }
    }

    // The launcher "Continue" path can fire again when StartNewGame changes
    // the state stack. During an MPC transfer, mark that auto-continue attempt
    // as already handled so it cannot start a second, competing save load.
    [HarmonyPatch]
    internal static class MpcSuppressNativeContinueDuringTransferPatch
    {
        private static MethodBase TargetMethod()
        {
            Type viewSubModule = AccessTools.TypeByName("SandBox.View.SandBoxViewSubModule");
            return viewSubModule == null
                ? null
                : AccessTools.Method(viewSubModule, "OnInitialState");
        }

        private static void Prefix(object __instance)
        {
            if (__instance == null || !MpcClientCampaignTransfer.IsTransferPending)
                return;

            try
            {
                FieldInfo latestSaveLoaded = AccessTools.Field(
                    __instance.GetType(),
                    "_latestSaveLoaded"
                );

                if (latestSaveLoaded == null ||
                    latestSaveLoaded.FieldType != typeof(bool) ||
                    (bool)latestSaveLoaded.GetValue(__instance))
                    return;

                latestSaveLoaded.SetValue(__instance, true);
                HostConsole.WriteLine(
                    "[*] Suppressed Sandbox auto-Continue while the Multiplayer Campaign save is loading."
                );
            }
            catch (Exception ex)
            {
                HostConsole.WriteLine(
                    "[!] Could not guard Sandbox auto-Continue: " + ex.Message
                );
            }
        }
    }
}



namespace MultiplayerCampaignRebuildLayer
{
    // Records the actual native Sandbox loading phase. Save transfer completion
    // alone does not prove that the engine accepted and initialized the campaign.
    [HarmonyPatch]
    internal static class MpcSandboxLoadDiagnostics
    {
        private static readonly object Sync = new object();
        private static string LastTransition = "";
        private static bool _fileLoggingEnabled;

        private static string TraceFilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Personal),
                    "Mount and Blade II Bannerlord",
                    "MPC_LoadTrace.txt"
                );
            }
        }

        internal static void Reset()
        {
            lock (Sync)
            {
                LastTransition = "";
                try
                {
                    string path = TraceFilePath;
                    string directory = Path.GetDirectoryName(path);
                    if (string.IsNullOrWhiteSpace(directory))
                        throw new InvalidOperationException("The Documents log folder could not be resolved.");

                    Directory.CreateDirectory(directory);
                    File.WriteAllText(
                        path,
                        "MULTIPLAYER CAMPAIGN LOAD TRACE" + Environment.NewLine +
                        "Started: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + Environment.NewLine +
                        "Log file: " + path + Environment.NewLine +
                        "----------------------------------------" + Environment.NewLine,
                        new UTF8Encoding(false)
                    );
                    _fileLoggingEnabled = true;
                    File.AppendAllText(
                        path,
                        "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "] [TRACE] Diagnostic file created." + Environment.NewLine,
                        new UTF8Encoding(false)
                    );
                }
                catch (Exception ex)
                {
                    _fileLoggingEnabled = false;
                    try
                    {
                        Debug.Print("[MultiplayerCampaign] [!] Could not create MPC_LoadTrace.txt: " + ex);
                    }
                    catch { }
                }
            }
        }

        internal static void Record(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            lock (Sync)
            {
                if (!_fileLoggingEnabled)
                    return;

                try
                {
                    File.AppendAllText(
                        TraceFilePath,
                        "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "] " + message + Environment.NewLine,
                        new UTF8Encoding(false)
                    );
                }
                catch (Exception ex)
                {
                    _fileLoggingEnabled = false;
                    try
                    {
                        Debug.Print("[MultiplayerCampaign] [!] MPC load trace file write failed: " + ex);
                    }
                    catch { }
                }
            }
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(SandBoxGameManager), "DoLoadingForGameManager");
        }

        private static void Prefix(object[] __args)
        {
            if (!MpcClientCampaignTransfer.IsTransferPending)
                return;

            string step = __args != null && __args.Length > 0
                ? Convert.ToString(__args[0])
                : "<unknown>";

            lock (Sync)
            {
                if (string.Equals(LastTransition, "ENTER:" + step, StringComparison.Ordinal))
                    return;

                LastTransition = "ENTER:" + step;
            }

            HostConsole.WriteLine("[LOAD TRACE] Sandbox loading entered: " + step);
            Record("SANDBOX: Entered loading step: " + step);
        }

        private static void Postfix(object[] __args)
        {
            if (!MpcClientCampaignTransfer.IsTransferPending)
                return;

            string step = __args != null && __args.Length > 0
                ? Convert.ToString(__args[0])
                : "<unknown>";
            string next = __args != null && __args.Length > 1
                ? Convert.ToString(__args[1])
                : "<unknown>";
            string transition = step + " -> " + next;

            lock (Sync)
            {
                if (string.Equals(LastTransition, transition, StringComparison.Ordinal))
                    return;

                LastTransition = transition;
            }

            HostConsole.WriteLine("[LOAD TRACE] Sandbox loading transition: " + transition);
            Record("SANDBOX: Transition: " + transition);
        }

        private static Exception Finalizer(Exception __exception, object[] __args)
        {
            if (__exception != null && MpcClientCampaignTransfer.IsTransferPending)
            {
                string step = __args != null && __args.Length > 0
                    ? Convert.ToString(__args[0])
                    : "<unknown>";
                HostConsole.WriteLine(
                    "[!] [LOAD TRACE] Exception in Sandbox loading step " +
                    step + ": " + __exception
                );
                Record("SANDBOX: Exception in loading step " + step + ": " + __exception);
            }

            return __exception;
        }
    }

    [HarmonyPatch(typeof(SandBoxGameManager), "OnLoadFinished")]
    internal static class MpcSandboxLoadFinishedDiagnostics
    {
        private static void Prefix()
        {
            if (!MpcClientCampaignTransfer.IsTransferPending)
                return;

            MpcSandboxLoadDiagnostics.Record("SANDBOX: SandBoxGameManager.OnLoadFinished entered.");
            HostConsole.WriteLine(
                "[LOAD TRACE] SandBoxGameManager.OnLoadFinished entered. Campaign=" +
                (Campaign.Current != null) +
                ", MainHero=" + (Hero.MainHero != null) +
                ", MainParty=" + (MobileParty.MainParty != null)
            );
        }

        private static void Postfix()
        {
            if (!MpcClientCampaignTransfer.IsTransferPending)
                return;

            string activeState = "<unknown>";
            try
            {
                activeState = Game.Current != null &&
                    Game.Current.GameStateManager != null &&
                    Game.Current.GameStateManager.ActiveState != null
                    ? Game.Current.GameStateManager.ActiveState.GetType().Name
                    : "null";
            }
            catch (Exception ex)
            {
                activeState = "state-read-error:" + ex.GetType().Name;
            }

            MpcSandboxLoadDiagnostics.Record(
                "SANDBOX: OnLoadFinished completed. Campaign=" + (Campaign.Current != null) +
                ", MainHero=" + (Hero.MainHero != null) + ", MainParty=" + (MobileParty.MainParty != null) +
                ", ActiveState=" + activeState
            );
            HostConsole.WriteLine(
                "[LOAD TRACE] SandBoxGameManager.OnLoadFinished completed. Campaign=" +
                (Campaign.Current != null) +
                ", MainHero=" + (Hero.MainHero != null) +
                ", MainParty=" + (MobileParty.MainParty != null) +
                ", ActiveState=" + activeState
            );
        }

        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null && MpcClientCampaignTransfer.IsTransferPending)
            {
                HostConsole.WriteLine(
                    "[!] [LOAD TRACE] Exception in SandBoxGameManager.OnLoadFinished: " +
                    __exception
                );
                MpcSandboxLoadDiagnostics.Record("SANDBOX: Exception in OnLoadFinished: " + __exception);
            }

            return __exception;
        }
    }
}

namespace MultiplayerCampaignRebuildLayer
{
    internal sealed class MpcPartyGroupData
    {
        public string Key;
        public readonly List<string> Parties = new List<string>();
    }

    internal sealed class MpcWorldRelationsData
    {
        public long Revision;
        public readonly List<MpcPartyGroupData> Sieges = new List<MpcPartyGroupData>();
        public readonly List<MpcPartyGroupData> Armies = new List<MpcPartyGroupData>();
        public readonly List<MpcPartyGroupData> Attached = new List<MpcPartyGroupData>();
        public readonly List<MpcPartyGroupData> Inside = new List<MpcPartyGroupData>();
        public readonly List<string> Fighting = new List<string>();
    }

    internal static class MpcWorldRelationsCodec
    {
        private const string Magic = "MPCREL1";
        private const int MaxGroups = 4096;
        private const int MaxPartyIds = 8192;
        private const int MaxPayload = 1024 * 1024;

        public static MpcWorldRelationsData Capture(long revision)
        {
            if (Campaign.Current == null)
                return null;

            MpcWorldRelationsData state = new MpcWorldRelationsData
            {
                Revision = revision
            };

            Dictionary<string, MpcPartyGroupData> sieges =
                new Dictionary<string, MpcPartyGroupData>(StringComparer.Ordinal);
            Dictionary<string, MpcPartyGroupData> armies =
                new Dictionary<string, MpcPartyGroupData>(StringComparer.Ordinal);
            Dictionary<string, MpcPartyGroupData> attached =
                new Dictionary<string, MpcPartyGroupData>(StringComparer.Ordinal);
            Dictionary<string, MpcPartyGroupData> inside =
                new Dictionary<string, MpcPartyGroupData>(StringComparer.Ordinal);

            foreach (MobileParty party in MobileParty.All)
            {
                if (party == null || !party.IsActive ||
                    string.IsNullOrWhiteSpace(party.StringId))
                    continue;

                if (party.MapEvent != null)
                    state.Fighting.Add(party.StringId);

                Settlement besieged = party.BesiegedSettlement;
                if (besieged != null)
                {
                    MpcPartyGroupData group = GetOrCreate(
                        sieges,
                        besieged.StringId
                    );

                    bool isLeader = besieged.SiegeEvent != null &&
                        besieged.SiegeEvent.BesiegerCamp != null &&
                        besieged.SiegeEvent.BesiegerCamp.LeaderParty == party;

                    if (isLeader)
                        group.Parties.Insert(0, party.StringId);
                    else
                        group.Parties.Add(party.StringId);
                }

                if (party.CurrentSettlement != null &&
                    !party.IsGarrison && !party.IsMilitia)
                {
                    GetOrCreate(
                        inside,
                        party.CurrentSettlement.StringId
                    ).Parties.Add(party.StringId);
                }

                if (party.Army != null && party.Army.LeaderParty == party)
                {
                    MpcPartyGroupData armyGroup =
                        GetOrCreate(armies, party.StringId);

                    foreach (MobileParty member in party.Army.Parties)
                    {
                        if (member != null && member != party &&
                            !string.IsNullOrWhiteSpace(member.StringId))
                            armyGroup.Parties.Add(member.StringId);
                    }

                    MpcPartyGroupData attachedGroup =
                        GetOrCreate(attached, party.StringId);

                    foreach (MobileParty member in party.AttachedParties)
                    {
                        if (member != null &&
                            !string.IsNullOrWhiteSpace(member.StringId))
                            attachedGroup.Parties.Add(member.StringId);
                    }
                }
            }

            CopyGroups(sieges, state.Sieges);
            CopyGroups(armies, state.Armies);
            CopyGroups(attached, state.Attached);
            CopyGroups(inside, state.Inside);

            return state;
        }

        private static MpcPartyGroupData GetOrCreate(
            Dictionary<string, MpcPartyGroupData> map,
            string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return new MpcPartyGroupData();

            MpcPartyGroupData group;
            if (!map.TryGetValue(key, out group))
            {
                group = new MpcPartyGroupData { Key = key };
                map.Add(key, group);
            }

            return group;
        }

        private static void CopyGroups(
            Dictionary<string, MpcPartyGroupData> source,
            List<MpcPartyGroupData> destination)
        {
            foreach (KeyValuePair<string, MpcPartyGroupData> pair in source)
            {
                pair.Value.Parties.Sort(StringComparer.Ordinal);
                destination.Add(pair.Value);
            }
        }

        public static byte[] Encode(MpcWorldRelationsData state)
        {
            if (state == null)
                return null;

            using (MemoryStream stream = new MemoryStream())
            using (System.IO.BinaryWriter writer =
                new System.IO.BinaryWriter(stream, Encoding.UTF8, true))
            {
                writer.Write(Magic);
                writer.Write(state.Revision);
                WriteGroups(writer, state.Sieges);
                WriteGroups(writer, state.Armies);
                WriteGroups(writer, state.Attached);
                WriteGroups(writer, state.Inside);

                writer.Write(Math.Min(state.Fighting.Count, MaxPartyIds));
                for (int i = 0; i < state.Fighting.Count && i < MaxPartyIds; i++)
                    writer.Write(state.Fighting[i] ?? "");

                writer.Flush();
                byte[] result = stream.ToArray();
                return result.Length <= MaxPayload ? result : null;
            }
        }

        private static void WriteGroups(
            System.IO.BinaryWriter writer,
            List<MpcPartyGroupData> groups)
        {
            int count = Math.Min(groups != null ? groups.Count : 0, MaxGroups);
            writer.Write(count);

            for (int i = 0; i < count; i++)
            {
                MpcPartyGroupData group = groups[i];
                writer.Write(group != null ? group.Key ?? "" : "");

                int partyCount = Math.Min(
                    group != null && group.Parties != null ? group.Parties.Count : 0,
                    MaxPartyIds
                );

                writer.Write(partyCount);
                for (int j = 0; j < partyCount; j++)
                    writer.Write(group.Parties[j] ?? "");
            }
        }

        public static bool TryDecode(
            byte[] payload,
            out MpcWorldRelationsData state)
        {
            state = null;

            if (payload == null || payload.Length == 0 ||
                payload.Length > MaxPayload)
                return false;

            try
            {
                using (MemoryStream stream = new MemoryStream(payload))
                using (System.IO.BinaryReader reader =
                    new System.IO.BinaryReader(stream, Encoding.UTF8, true))
                {
                    if (reader.ReadString() != Magic)
                        return false;

                    MpcWorldRelationsData parsed = new MpcWorldRelationsData
                    {
                        Revision = reader.ReadInt64()
                    };

                    if (!ReadGroups(reader, parsed.Sieges) ||
                        !ReadGroups(reader, parsed.Armies) ||
                        !ReadGroups(reader, parsed.Attached) ||
                        !ReadGroups(reader, parsed.Inside))
                        return false;

                    int fightingCount = reader.ReadInt32();
                    if (fightingCount < 0 || fightingCount > MaxPartyIds)
                        return false;

                    for (int i = 0; i < fightingCount; i++)
                    {
                        string id = reader.ReadString();
                        if (string.IsNullOrWhiteSpace(id) || id.Length > 256)
                            return false;

                        parsed.Fighting.Add(id);
                    }

                    if (stream.Position != stream.Length)
                        return false;

                    state = parsed;
                    return true;
                }
            }
            catch
            {
                state = null;
                return false;
            }
        }

        private static bool ReadGroups(
            System.IO.BinaryReader reader,
            List<MpcPartyGroupData> destination)
        {
            int groupCount = reader.ReadInt32();
            if (groupCount < 0 || groupCount > MaxGroups)
                return false;

            for (int i = 0; i < groupCount; i++)
            {
                MpcPartyGroupData group = new MpcPartyGroupData
                {
                    Key = reader.ReadString()
                };

                if (string.IsNullOrWhiteSpace(group.Key) || group.Key.Length > 256)
                    return false;

                int partyCount = reader.ReadInt32();
                if (partyCount < 0 || partyCount > MaxPartyIds)
                    return false;

                for (int j = 0; j < partyCount; j++)
                {
                    string partyId = reader.ReadString();
                    if (string.IsNullOrWhiteSpace(partyId) || partyId.Length > 256)
                        return false;

                    group.Parties.Add(partyId);
                }

                destination.Add(group);
            }

            return true;
        }
    }
}


namespace MultiplayerCampaignRebuildLayer
{
    internal static class MpcCampaignTimeAccess
    {
        private const BindingFlags Any =
            BindingFlags.Instance |
            BindingFlags.Public |
            BindingFlags.NonPublic;

        private static readonly PropertyInfo NumTicksProperty =
            typeof(CampaignTime).GetProperty(
                "NumTicks",
                BindingFlags.Instance |
                BindingFlags.Public |
                BindingFlags.NonPublic
            );

        private static readonly PropertyInfo MapTimeTrackerProperty =
            typeof(Campaign).GetProperty(
                "MapTimeTracker",
                BindingFlags.Instance |
                BindingFlags.Public |
                BindingFlags.NonPublic
            );

        private static FieldInfo _trackerTicksField;

        private static FieldInfo FindFieldInHierarchy(Type type, string fieldName)
        {
            while (type != null)
            {
                FieldInfo field = type.GetField(
                    fieldName,
                    Any | BindingFlags.DeclaredOnly
                );

                if (field != null)
                    return field;

                type = type.BaseType;
            }

            return null;
        }

        private static FieldInfo GetTrackerTicksField(object tracker)
        {
            if (tracker == null)
                return null;

            Type trackerType = tracker.GetType();
            if (_trackerTicksField != null &&
                _trackerTicksField.DeclaringType != null &&
                _trackerTicksField.DeclaringType.IsAssignableFrom(trackerType))
                return _trackerTicksField;

            _trackerTicksField = FindFieldInHierarchy(
                trackerType,
                "_numTicks"
            );

            return _trackerTicksField;
        }

        public static long GetTicks()
        {
            try
            {
                if (Campaign.Current != null && MapTimeTrackerProperty != null)
                {
                    object tracker = MapTimeTrackerProperty.GetValue(Campaign.Current);
                    FieldInfo field = GetTrackerTicksField(tracker);
                    if (field != null)
                    {
                        object raw = field.GetValue(tracker);
                        if (raw != null)
                            return Convert.ToInt64(raw);
                    }
                }
            }
            catch
            {
            }

            try
            {
                if (NumTicksProperty == null)
                    return 0L;

                object value = NumTicksProperty.GetValue(CampaignTime.Now);
                return value != null ? Convert.ToInt64(value) : 0L;
            }
            catch
            {
                return 0L;
            }
        }

        public static bool SetTicks(long ticks)
        {
            try
            {
                if (ticks < 0 || Campaign.Current == null ||
                    MapTimeTrackerProperty == null)
                    return false;

                object tracker = MapTimeTrackerProperty.GetValue(Campaign.Current);
                if (tracker == null)
                    return false;

                FieldInfo field = GetTrackerTicksField(tracker);
                if (field == null)
                    return false;

                object converted = field.FieldType == typeof(long)
                    ? (object)ticks
                    : Convert.ChangeType(ticks, field.FieldType);

                field.SetValue(tracker, converted);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
