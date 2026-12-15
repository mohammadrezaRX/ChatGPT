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

public static class WorldPartySynchronizer
{
    private sealed class WorldSnapshot
    {
        public string PartyId;

        public float X;

        public float Y;

        public int Size;

        public string Name;
    }

    private static readonly ConcurrentQueue<
        WorldSnapshot>
        Pending =
            new ConcurrentQueue<
                WorldSnapshot>();

    public static void EnqueueSnapshot(
        byte[] payload)
    {
        if (
            payload == null ||
            payload.Length == 0)
        {
            return;
        }

        try
        {
            using (
                MemoryStream stream =
                    new MemoryStream(
                        payload))
            using (
                System.IO.BinaryReader reader =
                    new System.IO.BinaryReader(
                        stream,
                        Encoding.UTF8,
                        true))
            {
                string partyId =
                    reader.ReadString();

                float x =
                    reader.ReadSingle();

                float y =
                    reader.ReadSingle();

                int size =
                    reader.ReadInt32();

                string name =
                    reader.ReadString();

                if (
                    string.IsNullOrWhiteSpace(
                        partyId))
                {
                    return;
                }

                if (
                    float.IsNaN(x) ||
                    float.IsInfinity(x) ||
                    float.IsNaN(y) ||
                    float.IsInfinity(y))
                {
                    return;
                }

                Pending.Enqueue(
                    new WorldSnapshot
                    {
                        PartyId =
                            partyId,

                        X =
                            x,

                        Y =
                            y,

                        Size =
                            Math.Max(
                                1,
                                Math.Min(
                                    10000,
                                    size
                                )
                            ),

                        Name =
                            name
                    }
                );
            }
        }
        catch
        {
        }
    }

    public static void ApplyPending(
        float dt)
    {
        /*
         * Do not modify Campaign parties here.
         *
         * This queue is intentionally retained so the
         * existing world synchronization protocol remains
         * compatible while Remote Player representation is
         * kept separate from Campaign MobileParty state.
         */

        int processed = 0;

        while (
            processed < 64 &&
            Pending.TryDequeue(
                out WorldSnapshot snapshot))
        {
            processed++;

            if (snapshot == null)
            {
                continue;
            }

            /*
             * World NPC synchronization is deliberately
             * conservative in this stable build.
             *
             * Remote players are handled by
             * RemotePlayerManager.
             */
        }
    }

    public static void Clear()
    {
        while (
            Pending.TryDequeue(
                out _))
        {
        }
    }
}





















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

        return
            (byte[])data.Clone();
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
    private static int _worldDataLength;
    private static DateTime _lastPacketUtc;
    private static DateTime _awaitingBeginUtc;
    private static bool _awaitingBegin;
    private const double ReceiveIdleTimeoutSeconds = 45.0;
    private const double BeginWaitTimeoutSeconds = 110.0;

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

    public static bool AwaitingTransferStart
    {
        get
        {
            lock (Sync)
                return _awaitingBegin;
        }
    }

    public static void ArmForIncomingTransfer()
    {
        lock (Sync)
        {
            _awaitingBegin = true;
            _awaitingBeginUtc = DateTime.UtcNow;
            _lastPacketUtc = DateTime.MinValue;
        }
    }


    /*
     * ========================================================
     * WORLD BEGIN
     * ========================================================
     */

    public static void HandleWorldBegin(byte[] payload)
    {
        try
        {
            if (payload == null || payload.Length == 0)
                throw new InvalidDataException("World-begin packet is empty.");

            long length;
            string sessionId;
            using (MemoryStream stream = new MemoryStream(payload))
            using (System.IO.BinaryReader reader = new System.IO.BinaryReader(stream, Encoding.UTF8, true))
            {
                length = reader.ReadInt64();
                sessionId = reader.ReadString();
                if (stream.Position != stream.Length)
                    throw new InvalidDataException("World-begin packet contains trailing data.");
            }

            if (length <= 0 || length > NetworkProtocol.MaxPacketSize * 128L)
                throw new InvalidDataException("Invalid world size.");

            string activeSessionId = MultiplayerSessionId.Get();
            if (string.IsNullOrWhiteSpace(activeSessionId) ||
                !string.Equals(sessionId, activeSessionId, StringComparison.Ordinal))
                throw new InvalidDataException("World-begin packet belongs to a different session.");

            lock (Sync)
            {
                if (_receiving)
                    throw new InvalidOperationException("A world transfer is already active.");

                _receiveStream = new MemoryStream((int)length);
                _expectedLength = length;
                _receivedLength = 0;
                _receiving = true;
                _complete = false;
                _worldData = null;
                _worldDataLength = 0;
                _awaitingBegin = false;
                _awaitingBeginUtc = DateTime.MinValue;
                _lastPacketUtc = DateTime.UtcNow;
            }

            MultiplayerConnectionStatus.Set(MultiplayerConnectionState.SynchronizingWorld);
            HostConsole.WriteLine("[*] Receiving campaign world...");
        }
        catch (Exception ex)
        {
            HostConsole.WriteLine("[!] World begin error: " + ex.Message);
            Clear();
            MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer.AbortTransfer(
                "The host sent an invalid campaign-transfer header: " + ex.Message);
        }
    }


    /*
     * ========================================================
     * WORLD CHUNK
     * ========================================================
     */

    public static void HandleWorldChunk(byte[] payload)
    {
        bool invalid = false;
        lock (Sync)
        {
            if (!_receiving || _receiveStream == null)
                return;

            if (payload == null || payload.Length == 0)
            {
                invalid = true;
            }
            else
            {
                long nextLength = _receivedLength + payload.Length;
                if (nextLength > _expectedLength)
                    invalid = true;
                else
                {
                    _receiveStream.Write(payload, 0, payload.Length);
                    _receivedLength = nextLength;
                    _lastPacketUtc = DateTime.UtcNow;
                }
            }

            if (invalid)
            {
                try { _receiveStream?.Dispose(); } catch { }
                _receiveStream = null;
                _receiving = false;
                _complete = false;
                _worldData = null;
                _worldDataLength = 0;
                _expectedLength = 0;
                _receivedLength = 0;
                _lastPacketUtc = DateTime.MinValue;
            }
        }

        if (invalid)
        {
            HostConsole.WriteLine("[!] World transfer chunk was invalid or exceeded the announced size.");
            MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer.AbortTransfer(
                "The campaign transfer contained an invalid or oversized data chunk.");
        }
    }


    /*
     * ========================================================
     * WORLD COMPLETE
     * ========================================================
     */

    public static void HandleWorldComplete(byte[] payload)
    {
        try
        {
            if (payload == null || payload.Length == 0)
                throw new InvalidDataException("World-complete packet is empty.");

            string sessionId;
            long completedUtcTicks;
            using (MemoryStream stream = new MemoryStream(payload))
            using (System.IO.BinaryReader reader = new System.IO.BinaryReader(stream, Encoding.UTF8, true))
            {
                sessionId = reader.ReadString();
                completedUtcTicks = reader.ReadInt64();
                if (stream.Position != stream.Length)
                    throw new InvalidDataException("World-complete packet contains trailing data.");
            }

            if (completedUtcTicks <= 0)
                throw new InvalidDataException("World-complete timestamp is invalid.");

            string activeSessionId = MultiplayerSessionId.Get();
            if (string.IsNullOrWhiteSpace(activeSessionId) ||
                !string.Equals(sessionId, activeSessionId, StringComparison.Ordinal))
                throw new InvalidDataException("World-complete packet belongs to a different session.");
        }
        catch (Exception ex)
        {
            HostConsole.WriteLine("[!] World-complete validation failed: " + ex.Message);
            Clear();
            MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer.AbortTransfer(
                "The host sent an invalid campaign-transfer completion packet: " + ex.Message);
            return;
        }

        bool incomplete = false;
        lock (Sync)
        {
            if (!_receiving || _receiveStream == null)
                incomplete = true;
            else if (_receivedLength != _expectedLength)
            {
                incomplete = true;
                try { _receiveStream.Dispose(); } catch { }
                _receiveStream = null;
                _receiving = false;
                _complete = false;
                _worldData = null;
                _worldDataLength = 0;
                _expectedLength = 0;
                _receivedLength = 0;
                _lastPacketUtc = DateTime.MinValue;
            }
            else
            {
                _worldData = _receiveStream.GetBuffer();
                _worldDataLength = (int)_receivedLength;
                _receiveStream.Dispose();
                _receiveStream = null;
                _receiving = false;
                _complete = true;
                _lastPacketUtc = DateTime.UtcNow;
            }
        }

        if (incomplete)
        {
            HostConsole.WriteLine("[!] World transfer completed before all campaign data arrived.");
            Clear();
            MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer.AbortTransfer(
                "The campaign transfer ended before all save data was received.");
            return;
        }

        HostConsole.WriteLine("[*] Campaign world received.");
    }


    /*
     * ========================================================
     * FINISH CLIENT LOAD
     * ========================================================
     */

    public static void FinishClientLoad()
    {
        byte[] world;
        int worldLength;
        lock (Sync)
        {
            if (!_complete || _worldData == null || _worldDataLength <= 0)
                return;
            world = _worldData;
            worldLength = _worldDataLength;
        }

        string heroId = MultiplayerCampaignRebuildLayer.MpcSession.HostHeroId;
        string clanId = MultiplayerCampaignRebuildLayer.MpcSession.HostClanId;
        string partyId = MultiplayerCampaignRebuildLayer.MpcSession.HostPartyId;

        if (!MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer.BeginLoad(
                world, worldLength, heroId, clanId, partyId))
        {
            MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer.AbortTransfer(
                "The received host campaign could not be prepared for loading.");
            return;
        }

        lock (Sync)
        {
            if (ReferenceEquals(_worldData, world))
            {
                _worldData = null;
                _worldDataLength = 0;
                _complete = false;
                _expectedLength = 0;
                _receivedLength = 0;
                _lastPacketUtc = DateTime.MinValue;
            }
        }
    }

    public static void TickTimeout()
    {
        bool beginTimedOut;
        bool receiveTimedOut;
        lock (Sync)
        {
            beginTimedOut = _awaitingBegin &&
                !_receiving &&
                (DateTime.UtcNow - _awaitingBeginUtc).TotalSeconds > BeginWaitTimeoutSeconds;

            receiveTimedOut = _receiving &&
                _lastPacketUtc != DateTime.MinValue &&
                (DateTime.UtcNow - _lastPacketUtc).TotalSeconds > ReceiveIdleTimeoutSeconds;
        }

        if (!beginTimedOut && !receiveTimedOut)
            return;

        Clear();
        if (beginTimedOut)
        {
            HostConsole.WriteLine("[!] Host did not begin sending the campaign save in time.");
            MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer.AbortTransfer(
                "The host did not start the campaign transfer before the timeout.");
        }
        else
        {
            HostConsole.WriteLine("[!] Campaign transfer timed out while waiting for data.");
            MultiplayerCampaignRebuildLayer.MpcClientCampaignTransfer.AbortTransfer(
                "The host stopped sending campaign data before the transfer completed.");
        }
    }


    public static byte[] GetReceivedWorld()
    {
        lock (Sync)
        {
            if (_worldData == null)
            {
                return null;
            }

            byte[] copy = new byte[_worldDataLength];
            Buffer.BlockCopy(_worldData, 0, copy, 0, _worldDataLength);
            return copy;
        }
    }


    public static void Clear()
    {
        lock (Sync)
        {
            if (_receiveStream != null)
            {
                try
                {
                    _receiveStream.Dispose();
                }
                catch
                {
                }
            }

            _receiveStream =
                null;

            _worldData =
                null;

            _worldDataLength = 0;

            _expectedLength =
                0;

            _receivedLength =
                0;

            _receiving =
                false;

            _complete =
                false;

            _lastPacketUtc = DateTime.MinValue;
            _awaitingBegin = false;
            _awaitingBeginUtc = DateTime.MinValue;
        }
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

internal static class ExistingWorldTransferProvider
{
    private static readonly object Sync =
        new object();

    private static byte[] _worldData;

    public static void SetWorldData(
        byte[] data)
    {
        lock (Sync)
        {
            if (
                data == null ||
                data.Length == 0)
            {
                _worldData =
                    null;

                return;
            }

            _worldData =
                (byte[])data.Clone();
        }
    }

    public static byte[] TryGetWorldData()
    {
        lock (Sync)
        {
            if (
                _worldData == null ||
                _worldData.Length == 0)
            {
                return null;
            }

            return
                (byte[])_worldData.Clone();
        }
    }

    public static void Clear()
    {
        lock (Sync)
        {
            _worldData =
                null;
        }
    }
}





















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

internal sealed class WorldTransferReceiver
{
    private readonly object _sync =
        new object();

    private MemoryStream _stream;

    private long _expected;

    private long _received;

    private bool _active;

    private bool _completed;

    public bool Active
    {
        get
        {
            lock (_sync)
            {
                return _active;
            }
        }
    }

    public bool Completed
    {
        get
        {
            lock (_sync)
            {
                return _completed;
            }
        }
    }

    public void Begin(
        long expected)
    {
        if (
            !WorldTransferValidator
                .IsValidLength(
                    expected))
        {
            throw new ArgumentOutOfRangeException(
                nameof(expected)
            );
        }

        lock (_sync)
        {
            _stream?.Dispose();

            _stream =
                new MemoryStream();

            _expected =
                expected;

            _received =
                0;

            _active =
                true;

            _completed =
                false;
        }
    }

    public bool AddChunk(
        byte[] chunk)
    {
        if (
            !WorldTransferValidator
                .IsValidChunk(
                    chunk))
        {
            return false;
        }

        lock (_sync)
        {
            if (
                !_active ||
                _stream == null)
            {
                return false;
            }

            if (
                _received +
                chunk.Length >
                _expected)
            {
                ResetLocked();

                return false;
            }

            _stream.Write(
                chunk,
                0,
                chunk.Length
            );

            _received +=
                chunk.Length;

            return true;
        }
    }

    public bool Complete()
    {
        lock (_sync)
        {
            if (
                !_active ||
                _stream == null)
            {
                return false;
            }

            if (
                !WorldTransferValidator
                    .IsComplete(
                        _received,
                        _expected))
            {
                return false;
            }

            _active =
                false;

            _completed =
                true;

            return true;
        }
    }

    public byte[] GetData()
    {
        lock (_sync)
        {
            if (
                !_completed ||
                _stream == null)
            {
                return null;
            }

            return
                _stream.ToArray();
        }
    }

    public void Reset()
    {
        lock (_sync)
        {
            ResetLocked();
        }
    }

    private void ResetLocked()
    {
        try
        {
            _stream?.Dispose();
        }
        catch
        {
        }

        _stream =
            null;

        _expected =
            0;

        _received =
            0;

        _active =
            false;

        _completed =
            false;
    }
}





















// ============================================================
// WORLD TRANSFER SERVICE
// ============================================================

public static class WorldTransferService
{
    private static readonly WorldTransferReceiver
        Receiver =
            new WorldTransferReceiver();

    public static void ReceiveBegin(
        byte[] payload)
    {
        if (
            payload == null ||
            payload.Length == 0)
        {
            return;
        }

        try
        {
            long length;

            using (
                MemoryStream stream =
                    new MemoryStream(
                        payload))
            using (
                BinaryReader reader =
                    new BinaryReader(
                        stream,
                        Encoding.UTF8,
                        true))
            {
                length =
                    reader.ReadInt64();

                /*
                 * Session ID is optional for compatibility
                 * with older packets.
                 */

                if (
                    stream.Position <
                    stream.Length)
                {
                    reader.ReadString();
                }
            }

            if (
                !WorldTransferValidator
                    .IsValidLength(
                        length))
            {
                HostConsole.WriteLine(
                    "[!] Invalid world transfer size."
                );

                return;
            }

            Receiver.Begin(
                length
            );

            MultiplayerWorldSyncState
                .Begin(
                    length
                );

            WorldSynchronizationController
                .SetClientWorldReady(
                    false
                );
        }
        catch (Exception ex)
        {
            HostConsole.WriteLine(
                "[!] World begin error: " +
                ex.Message
            );
        }
    }

    public static void ReceiveChunk(
        byte[] payload)
    {
        if (
            !WorldTransferValidator
                .IsValidChunk(
                    payload))
        {
            return;
        }

        if (
            Receiver.AddChunk(
                payload))
        {
            MultiplayerWorldSyncState
                .Add(
                    payload.Length
                );
        }
    }

    public static void ReceiveComplete(
        byte[] payload)
    {
        if (!Receiver.Complete())
        {
            HostConsole.WriteLine(
                "[!] World transfer was incomplete."
            );

            return;
        }

        MultiplayerWorldSyncState
            .Complete();

        WorldSynchronizationController
            .SetClientWorldReady(
                true
            );

        HostConsole.WriteLine(
            "[*] World synchronization completed."
        );
    }

    public static byte[] GetWorldData()
    {
        return
            Receiver.GetData();
    }

    public static void Reset()
    {
        Receiver.Reset();

        MultiplayerWorldSyncState
            .Reset();

        WorldSynchronizationController
            .Reset();
    }
}





















// ============================================================
// WORLD TRANSFER HOST SERVICE
// ============================================================

internal static class WorldTransferHostService
{
    private const int ChunkSize =
        48 * 1024;

    public static async Task SendData(
        HostClientConnection client,
        byte[] world)
    {
        if (client == null)
            throw new ArgumentNullException("client");

        if (!client.IsConnected)
            throw new IOException("The guest disconnected before campaign transfer started.");

        if (world == null || world.Length == 0)
        {
            client.SendError("The host campaign save is empty.");
            throw new InvalidDataException("The host campaign save is empty.");
        }

        if (!WorldTransferValidator.IsValidLength(world.LongLength))
        {
            client.SendError("The host campaign save exceeds the LAN transfer limit.");
            throw new InvalidDataException("The host campaign save exceeds the LAN transfer limit.");
        }

        if (!client.TrySend(
            new NetworkMessageData(
                NetworkPacketType.WorldBegin,
                WorldTransferPacketBuilder.BuildBegin(world.LongLength))))
            throw new IOException("Could not send the campaign-transfer header.");

        int offset = 0;
        while (offset < world.Length && client.IsConnected)
        {
            int count = Math.Min(ChunkSize, world.Length - offset);
            byte[] chunk = new byte[count];
            Buffer.BlockCopy(world, offset, chunk, 0, count);

            if (!client.TrySend(
                new NetworkMessageData(
                    NetworkPacketType.WorldChunk,
                    WorldTransferPacketBuilder.BuildChunk(chunk))))
                throw new IOException("Campaign transfer connection closed while sending data.");

            offset += count;
            await Task.Yield();
        }

        if (!client.IsConnected || offset != world.Length)
            throw new IOException("The guest disconnected before the complete campaign save was sent.");

        if (!client.TrySend(
            new NetworkMessageData(
                NetworkPacketType.WorldComplete,
                WorldTransferPacketBuilder.BuildComplete())))
            throw new IOException("Could not send the campaign-transfer completion packet.");
    }

    public static async Task Send(
        HostClientConnection client)
    {
        if (client == null)
        {
            return;
        }

        byte[] world =
            ExistingWorldTransferProvider
                .TryGetWorldData();

        if (
            world == null ||
            world.Length == 0)
        {
            world =
                BuildCurrentWorldSnapshot();
        }

        if (
            world == null ||
            world.Length == 0)
        {
            client.SendError(
                "World data unavailable."
            );

            return;
        }

        byte[] begin =
            WorldTransferPacketBuilder
                .BuildBegin(
                    world.Length
                );

        client.Send(
            new NetworkMessageData(
                NetworkPacketType.WorldBegin,
                begin
            )
        );

        int offset =
            0;

        while (
            offset <
            world.Length)
        {
            int count =
                Math.Min(
                    ChunkSize,
                    world.Length -
                    offset
                );

            byte[] chunk =
                new byte[count];

            Buffer.BlockCopy(
                world,
                offset,
                chunk,
                0,
                count
            );

            byte[] packet =
                WorldTransferPacketBuilder
                    .BuildChunk(
                        chunk
                    );

            if (packet == null)
            {
                break;
            }

            client.Send(
                new NetworkMessageData(
                    NetworkPacketType.WorldChunk,
                    packet
                )
            );

            offset +=
                count;

            await Task.Yield();
        }

        client.Send(
            new NetworkMessageData(
                NetworkPacketType.WorldComplete,
                WorldTransferPacketBuilder
                    .BuildComplete()
            )
        );
    }

    private static byte[]
        BuildCurrentWorldSnapshot()
    {
        /*
         * The actual project's existing world-transfer
         * provider should fill this data when available.
         */

        byte[] data =
            ExistingWorldTransferProvider
                .TryGetWorldData();

        if (
            data != null &&
            data.Length > 0)
        {
            return data;
        }

        /*
         * Never substitute a marker string for a real Campaign save.
         * A client must only receive a complete, loadable save file.
         */
        return null;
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
// WORLD TRANSFER FIXES
// ============================================================

// ============================================================
// CONSOLIDATED NETWORK FIXES
// ============================================================

// --- MpcWorldTransferGuard.cs ---
internal static class MpcWorldTransferGuardState
    {
        private static readonly object Sync = new object();
        private static readonly HashSet<HostClientConnection> Sent = new HashSet<HostClientConnection>();

        public static bool AllowInitial(HostClientConnection connection)
        {
            if (connection == null)
                return false;

            lock (Sync)
            {
                if (Sent.Contains(connection))
                    return false;

                Sent.Add(connection);
                return true;
            }
        }

        public static void Remove(HostClientConnection connection)
        {
            if (connection == null)
                return;

            lock (Sync)
            {
                Sent.Remove(connection);
            }
        }
    }

    [HarmonyPatch(typeof(HostClientConnection), "SendWorldSafelyAsync")]
    internal static class MpcWorldTransferDuplicatePatch
    {
        private static bool Prefix(HostClientConnection __instance, ref Task __result)
        {
            __result = Task.CompletedTask;
            try
            {
                HostConsole.WriteLine("[*] Suppressed legacy cached-world send; join uses a fresh host campaign save.");
            }
            catch
            {
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(HostClientConnection), "Close")]
    internal static class MpcWorldTransferConnectionCleanupPatch
    {
        private static void Postfix(HostClientConnection __instance)
        {
            MpcWorldTransferGuardState.Remove(__instance);
        }
    }


// --- MpcWorldTransferBridge.cs ---
internal static class MpcWorldTransferBridge
{
    [HarmonyPatch(typeof(MultiplayerWorldTransfer), "HandleWorldBegin")]
    private static class BeginPatch
    {
        private static void Prefix()
        {
            MultiplayerConnectionStatus.Set(
                MultiplayerConnectionState
                    .SynchronizingWorld
            );
        }
    }

    [HarmonyPatch(typeof(MultiplayerWorldTransfer), "HandleWorldComplete")]
    private static class CompletePatch
    {
        private static void Postfix()
        {
            // Complete means bytes arrived, not that the campaign is loaded.
            MultiplayerConnectionStatus.Set(
                MultiplayerConnectionState
                    .SynchronizingWorld
            );
        }
    }
}


// --- MpcWorldTransferRuntimeFix.cs ---
internal static class MpcWorldTransferRuntimeFix
    {
        private static readonly object Sync = new object();
        private static readonly HashSet<HostClientConnection> WorldSent =
            new HashSet<HostClientConnection>();

        public static bool ShouldSendWorld(HostClientConnection client)
        {
            if (client == null)
                return false;

            lock (Sync)
            {
                if (WorldSent.Contains(client))
                    return false;

                WorldSent.Add(client);
                return true;
            }
        }

        public static void ForgetClient(HostClientConnection client)
        {
            if (client == null)
                return;

            lock (Sync)
            {
                WorldSent.Remove(client);
            }
        }
    }

    [HarmonyPatch(typeof(WorldTransferHostService), "Send")]
    internal static class MpcWorldTransferHostOncePatch
    {
        private static bool Prefix(HostClientConnection client)
        {
            try
            {
                HostConsole.WriteLine("[*] Suppressed legacy ExistingWorldTransferProvider send; authoritative save transfer owns this join.");
            }
            catch
            {
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(HostClientConnection), "Close")]
    internal static class MpcWorldTransferClientClosePatch
    {
        private static void Prefix(HostClientConnection __instance)
        {
            try
            {
                MpcWorldTransferRuntimeFix.ForgetClient(__instance);
            }
            catch
            {
            }
        }
    }

}


namespace MultiplayerCampaignRebuildLayer
{
    internal static class MpcSaveFilePath
    {
        private static string GetSaveRoot()
        {
            // Use Bannerlord's own resolved save root first. This respects
            // redirected Documents folders and the active platform save driver.
            try
            {
                string gameSaveRoot = FilePaths.SavePath.Path;
                if (!string.IsNullOrWhiteSpace(gameSaveRoot))
                    return gameSaveRoot;
            }
            catch
            {
            }

            // Fallback for environments where the game's path provider is not
            // initialized yet (for example during an early module callback).
            string personal = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
            if (string.IsNullOrWhiteSpace(personal))
                throw new InvalidOperationException("Neither Bannerlord's save path nor the Windows Documents folder could be resolved.");

            return Path.Combine(
                personal,
                "Mount and Blade II Bannerlord",
                "Game Saves"
            );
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
                string[] matches = Directory.GetFiles(
                    root,
                    fileName,
                    SearchOption.AllDirectories
                );

                if (matches.Length == 1)
                    return matches[0];

                if (matches.Length > 1)
                {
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
            }
            catch
            {
                // A custom save directory may be inaccessible; callers report
                // the missing save through the normal transfer error path.
            }

            return null;
        }

        private static string ResolveWriteDirectory(string root)
        {
            string nativeDirectory = Path.Combine(root, "Native");

            // Prefer Native when it already contains real campaign saves.
            if (Directory.Exists(nativeDirectory))
            {
                try
                {
                    if (Directory.GetFiles(
                        nativeDirectory,
                        "*.sav",
                        SearchOption.TopDirectoryOnly).Length > 0)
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
                    string[] rootSaves = Directory.GetFiles(
                        root,
                        "*.sav",
                        SearchOption.TopDirectoryOnly);

                    if (rootSaves.Length > 0)
                        return root;

                    string[] allSaves = Directory.GetFiles(
                        root,
                        "*.sav",
                        SearchOption.AllDirectories
                    );

                    string latestDirectory = null;
                    DateTime latestWrite = DateTime.MinValue;

                    for (int i = 0; i < allSaves.Length; i++)
                    {
                        DateTime writeTime = File.GetLastWriteTimeUtc(allSaves[i]);
                        if (writeTime > latestWrite)
                        {
                            latestWrite = writeTime;
                            latestDirectory = Path.GetDirectoryName(allSaves[i]);
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(latestDirectory))
                        return latestDirectory;
                }
                catch
                {
                }
            }

            // Standard Bannerlord campaign save location for a fresh profile.
            return nativeDirectory;
        }
    }

    internal static class MpcHostCampaignSaveTransfer
    {
        private const string SaveNamePrefix = "mcc_h_";

        private static readonly object Sync = new object();
        private static string _saveName;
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
                _startedUtc = DateTime.UtcNow;
                _saveName = saveName;
                _callbackCompleted = false;
                _callbackFailed = false;
                _callbackError = null;
            }

            try
            {
                string savePath = BuildSavePath(saveName);
                string directory = Path.GetDirectoryName(savePath);
                if (string.IsNullOrWhiteSpace(directory))
                    throw new InvalidOperationException("The Bannerlord save folder could not be resolved.");

                Directory.CreateDirectory(directory);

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

            lock (Sync)
            {
                if (!_active)
                    return;

                client = _client;
                callbackCompleted = _callbackCompleted;
                callbackFailed = _callbackFailed;
                callbackError = _callbackError;
                saveName = _saveName;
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

            try
            {
                string savePath = MpcSaveFilePath.FindExistingPath(saveName);
                if (string.IsNullOrWhiteSpace(savePath) || !File.Exists(savePath))
                    return;

                FileInfo info = new FileInfo(savePath);
                if (info.Length <= 0 ||
                    info.LastWriteTimeUtc < _startedUtc.AddSeconds(-1))
                    return;

                byte[] bytes = File.ReadAllBytes(savePath);
                if (bytes == null || bytes.Length == 0)
                    return;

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
                }

                // Keep the save file: Bannerlord may have made this slot the active
                // campaign save target when SaveAsCurrentGame completed.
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
                await WorldTransferHostService.SendData(client, bytes);
                HostConsole.WriteLine("[*] Authoritative host campaign sent to guest.");
            }
            catch (Exception ex)
            {
                try
                {
                    client.SendError("Campaign transfer failed: " + ex.Message);
                    client.Close();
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
        private static string _pendingCleanupSaveName;

        private static string BuildSavePath(string saveName)
        {
            return MpcSaveFilePath.BuildPath(saveName);
        }

        private static bool CleanupTemporarySave(string saveName)
        {
            if (string.IsNullOrWhiteSpace(saveName))
                return true;

            bool deletedByGame = false;
            try
            {
                deletedByGame = MBSaveLoad.DeleteSaveGame(saveName);
            }
            catch
            {
            }

            try
            {
                string savePath =
                    MpcSaveFilePath.FindExistingPath(saveName) ??
                    BuildSavePath(saveName);

                if (File.Exists(savePath))
                    File.Delete(savePath);

                return !File.Exists(savePath);
            }
            catch
            {
                return false;
            }
        }

        public static bool BeginLoad(
            byte[] saveBytes,
            int saveLength,
            string heroId,
            string clanId,
            string partyId)
        {
            if (saveBytes == null || saveLength <= 0 ||
                saveLength > saveBytes.Length ||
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
                {
                    CleanupTemporarySave(clientSaveName);
                    return false;
                }

                try
                {
                    string clientSavePath = BuildSavePath(clientSaveName);
                    string directory = Path.GetDirectoryName(clientSavePath);
                    if (string.IsNullOrWhiteSpace(directory))
                        throw new InvalidOperationException("The Bannerlord save folder could not be resolved.");

                    Directory.CreateDirectory(directory);
                    using (FileStream output = new FileStream(
                        clientSavePath,
                        FileMode.Create,
                        FileAccess.Write,
                        FileShare.Read))
                    {
                        output.Write(saveBytes, 0, saveLength);
                        output.Flush();
                    }

                    if (!MBSaveLoad.IsSaveGameFileExists(clientSaveName))
                        throw new InvalidOperationException(
                            "Bannerlord did not register the received campaign save at: " +
                            clientSavePath
                        );

                    _clientSaveName = clientSaveName;
                    _heroId = heroId;
                    _clanId = clanId;
                    _partyId = partyId;
                    _lastError = null;
                    _phase = Game.Current != null
                        ? LoadPhase.EndingCampaign
                        : LoadPhase.WaitingForMenu;
                    _phaseStartedUtc = DateTime.UtcNow;
                    _menuStableSeconds = 0f;

                    MultiplayerCampaignSubModule.BeginTransferredWorldLoad();
                }
                catch (Exception ex)
                {
                    _lastError = ex.Message;
                    HostConsole.WriteLine("[!] Could not write the received campaign save: " + ex.Message);
                    CleanupTemporarySave(clientSaveName);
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
                if (!string.IsNullOrWhiteSpace(_clientSaveName))
                    _pendingCleanupSaveName = _clientSaveName;

                _phase = LoadPhase.Idle;
                _heroId = "";
                _clanId = "";
                _partyId = "";
                _lastError = null;
                _menuStableSeconds = 0f;
                _clientSaveName = null;
            }

            MultiplayerCampaignSubModule.EndTransferredWorldLoad();
        }

        public static bool IsActive
        {
            get
            {
                lock (Sync)
                    return _phase != LoadPhase.Idle;
            }
        }

        public static void Tick(float dt)
        {
            string cleanupSaveName = null;
            LoadPhase phase;
            lock (Sync)
            {
                phase = _phase;
                if (phase == LoadPhase.Idle)
                    cleanupSaveName = _pendingCleanupSaveName;
            }

            if (!string.IsNullOrWhiteSpace(cleanupSaveName) && IsAtMainMenu() &&
                CleanupTemporarySave(cleanupSaveName))
            {
                lock (Sync)
                {
                    if (string.Equals(_pendingCleanupSaveName, cleanupSaveName, StringComparison.Ordinal))
                        _pendingCleanupSaveName = null;
                }
            }

            if (phase == LoadPhase.Idle)
                return;

            MultiplayerNetworkClient networkClient =
                MultiplayerNetworkClient.Instance;

            if (networkClient == null || !networkClient.IsConnected)
            {
                Fail("The host disconnected before the campaign transfer finished.");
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
                try
                {
                    lock (Sync)
                    {
                        if (_phase != LoadPhase.EndingCampaign)
                            return;

                        _phase = LoadPhase.WaitingForMenu;
                        _phaseStartedUtc = DateTime.UtcNow;
                        _menuStableSeconds = 0f;
                    }

                    if (Game.Current != null)
                    {
                        HostConsole.WriteLine(
                            "[*] Closing the local campaign on the application tick..."
                        );
                        MBGameManager.EndGame();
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

                    LoadResult result = MBSaveLoad.LoadSaveGameData(clientSaveName);
                    if (result == null || !result.Successful)
                        throw new InvalidOperationException("The transferred host campaign save could not be loaded.");

                    SandBoxGameManager sandboxManager =
                        new SandBoxGameManager(result);

                    lock (Sync)
                    {
                        _phase = LoadPhase.WaitingForCampaign;
                        _phaseStartedUtc = DateTime.UtcNow;
                    }

                    HostConsole.WriteLine("[*] Starting the received host campaign...");
                    MBGameManager.StartNewGame(sandboxManager);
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
            if (Game.Current != null)
                return false;

            GameStateManager manager = GameStateManager.Current;
            return manager != null && manager.ActiveState is InitialState;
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

            try
            {
                ChangePlayerCharacterAction.Apply(hero);

                MethodInfo setter = AccessTools.PropertySetter(
                    typeof(Campaign),
                    "PlayerDefaultFaction"
                );

                if (setter != null)
                    setter.Invoke(Campaign.Current, new object[] { clan });

                if (Hero.MainHero != hero || MobileParty.MainParty != party)
                    throw new InvalidOperationException("Bannerlord did not switch to the joining player's campaign character.");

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

                MultiplayerCampaignSubModule.EndTransferredWorldLoad();

                lock (Sync)
                {
                    _phase = LoadPhase.Idle;
                    _heroId = "";
                    _clanId = "";
                    _partyId = "";
                    _clientSaveName = null;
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

        public static void AbortTransfer(string message)
        {
            Fail(message);
        }

        private static void Fail(string message)
        {
            bool mustExitCampaign;
            lock (Sync)
            {
                mustExitCampaign = _phase != LoadPhase.Idle ||
                    !string.IsNullOrWhiteSpace(_clientSaveName);

                if (!string.IsNullOrWhiteSpace(_clientSaveName))
                    _pendingCleanupSaveName = _clientSaveName;

                _phase = LoadPhase.Idle;
                _heroId = "";
                _clanId = "";
                _partyId = "";
                _lastError = message;
                _clientSaveName = null;
                _menuStableSeconds = 0f;
            }

            // Keep the temporary save until Bannerlord has fully returned
            // to the main menu; it may still be the active loading slot.
            HostConsole.WriteLine("[!] " + message);
            try { CampaignMessageFeed.Show(message); } catch { }

            MultiplayerWorldTransfer.Clear();
            if (mustExitCampaign ||
                MultiplayerNetworkClient.Instance.IsWorldLoaded ||
                MultiplayerSessionState.IsClient)
                MpcNetworkReconnectController.RequestClientCampaignExit();

            MultiplayerCampaignSubModule.EndTransferredWorldLoad();

            try
            {
                MultiplayerNetworkClient.Instance.Disconnect();
            }
            catch
            {
            }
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

        public static long GetTicks()
        {
            try
            {
                if (NumTicksProperty == null)
                    return 0L;

                object value = NumTicksProperty.GetValue(CampaignTime.Now);
                return value is long ticks ? ticks : 0L;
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
                if (Campaign.Current == null || MapTimeTrackerProperty == null)
                    return false;

                object tracker =
                    MapTimeTrackerProperty.GetValue(Campaign.Current);

                if (tracker == null)
                    return false;

                if (_trackerTicksField == null)
                {
                    _trackerTicksField = tracker.GetType().GetField(
                        "_numTicks",
                        Any
                    );
                }

                if (_trackerTicksField == null)
                    return false;

                _trackerTicksField.SetValue(tracker, ticks);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
