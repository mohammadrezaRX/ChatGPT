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
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.GauntletUI;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.ViewModelCollection.InitialMenu;
using TaleWorlds.MountAndBlade;
using TaleWorlds.SaveSystem.Load;
using TaleWorlds.SaveSystem;
using TaleWorlds.ScreenSystem;





















// ============================================================
// REMOTE PLAYER PARTY CACHE
// ============================================================

internal static class CampaignMapRemotePartyCache
{
    private static readonly object Sync =
        new object();

    private static readonly Dictionary<
        string,
        int>
        Sizes =
            new Dictionary<
                string,
                int>();

    public static void Update()
    {
        CampaignMapRemotePlayerData[] players =
            CampaignMapRemotePlayerRegistry
                .Snapshot();

        lock (Sync)
        {
            HashSet<string> current =
                new HashSet<string>();

            if (players != null)
            {
                for (
                    int i = 0;
                    i < players.Length;
                    i++)
                {
                    CampaignMapRemotePlayerData player =
                        players[i];

                    if (
                        player == null ||
                        string.IsNullOrWhiteSpace(
                            player.PlayerId))
                    {
                        continue;
                    }

                    current.Add(
                        player.PlayerId
                    );

                    Sizes[
                        player.PlayerId] =
                        Math.Max(
                            1,
                            player.PartySize
                        );
                }
            }

            List<string> remove =
                new List<string>();

            foreach (
                KeyValuePair<
                    string,
                    int>
                pair in Sizes)
            {
                if (
                    !current.Contains(
                        pair.Key))
                {
                    remove.Add(
                        pair.Key
                    );
                }
            }

            for (
                int i = 0;
                i < remove.Count;
                i++)
            {
                Sizes.Remove(
                    remove[i]
                );
            }
        }
    }

    public static int Get(
        string playerId)
    {
        if (
            string.IsNullOrWhiteSpace(
                playerId))
        {
            return 1;
        }

        lock (Sync)
        {
            int size;

            if (
                Sizes.TryGetValue(
                    playerId,
                    out size))
            {
                return
                    Math.Max(
                        1,
                        size
                    );
            }
        }

        return 1;
    }

    public static void Clear()
    {
        lock (Sync)
        {
            Sizes.Clear();
        }
    }
}





















// ============================================================
// REMOTE PLAYER PARTY SIZE REGISTRY
// ============================================================

public static class RemotePlayerPartyRegistry
{
    private static readonly object Sync =
        new object();

    private static readonly Dictionary<
        string,
        int>
        Sizes =
            new Dictionary<
                string,
                int>();

    public static void Set(
        string id,
        int size)
    {
        if (
            string.IsNullOrWhiteSpace(
                id))
        {
            return;
        }

        size =
            NetworkUtilities.SafePartySize(
                size
            );

        lock (Sync)
        {
            Sizes[id] =
                size;
        }
    }

    public static int Get(
        string id)
    {
        if (
            string.IsNullOrWhiteSpace(
                id))
        {
            return 1;
        }

        lock (Sync)
        {
            int size;

            if (
                Sizes.TryGetValue(
                    id,
                    out size))
            {
                return
                    NetworkUtilities.SafePartySize(
                        size
                    );
            }
        }

        return 1;
    }

    public static void Remove(
        string id)
    {
        if (
            string.IsNullOrWhiteSpace(
                id))
        {
            return;
        }

        lock (Sync)
        {
            Sizes.Remove(
                id
            );
        }
    }

    public static void Clear()
    {
        lock (Sync)
        {
            Sizes.Clear();
        }
    }
}





















// ============================================================
// REMOTE PLAYER PARTY SERVICE
// ============================================================

internal static class RemotePlayerPartyService
{
    public static void Update(
        string id,
        int size)
    {
        if (
            string.IsNullOrWhiteSpace(
                id))
        {
            return;
        }

        size =
            NetworkUtilities.SafePartySize(
                size
            );

        RemotePlayerState state;

        if (
            !RemotePlayerManager.TryGet(
                id,
                out state))
        {
            return;
        }

        if (state == null)
        {
            return;
        }

        state.PartySize =
            size;

        RemotePlayerPartyRegistry
            .Set(
                id,
                size
            );
    }
}





















// ============================================================
// REMOTE PLAYER PARTY COUNT
// ============================================================

public static class RemotePlayerPartyCount
{
    public static int Get(
        string playerId)
    {
        return
            RemotePlayerPartyRegistry
                .Get(
                    playerId
                );
    }
}


namespace MultiplayerCampaignRebuildLayer
{

    internal static class MpcClientParty
    {
        private static readonly object Sync = new object();
        private static Hero Hero;
        private static MobileParty Party;
        private static Clan Clan;
        private static string CharacterId = "";

        public static MobileParty ActiveParty
        {
            get { lock (Sync) { return Party; } }
        }

        public static Hero ActiveHero
        {
            get { lock (Sync) { return Hero; } }
        }

        public static MobileParty Ensure()
        {
            if (Campaign.Current == null)
                return null;

            MpcSession.SelectOrCreateIdentityFromCurrentPlayer();

            lock (Sync)
            {
                if (Party != null && Party != MobileParty.MainParty)
                    return Party;

                CharacterId = MpcSession.Id;
                if (string.IsNullOrWhiteSpace(CharacterId))
                    return null;

                try
                {
                    string heroId = "mpc.client.hero." + CharacterId;
                    Hero = TaleWorlds.CampaignSystem.Hero.Find(heroId);

                    if (Hero == null)
                    {
                        CharacterObject template = CharacterObject.PlayerCharacter;
                        if (template == null)
                            return null;

                        CharacterObject clone = CharacterObject.CreateFrom(template);
                        Hero created;
                        if (!HeroCreator.CreateBasicHero(heroId, clone, out created, true))
                            created = TaleWorlds.CampaignSystem.Hero.Find(heroId);

                        Hero = created;
                    }

                    if (Hero == null)
                        return null;

                    string clanId = "mpc.client.clan." + CharacterId;
                    Clan = TaleWorlds.CampaignSystem.Clan.FindFirst(
                        c => c != null && c.StringId == clanId);
                    if (Clan == null)
                        Clan = TaleWorlds.CampaignSystem.Clan.CreateClan(clanId);

                    if (Clan != null)
                    {
                        try { Clan.SetLeader(Hero); } catch { }
                    }

                    Party = Helpers.MobilePartyHelper.CreateNewClanMobileParty(Hero, Clan);
                    if (Party == MobileParty.MainParty)
                    {
                        Party = null;
                        return null;
                    }

                    if (Party != null)
                    {
                        try { Party.Party.SetCustomName(new TextObject(MpcSession.Name)); } catch { }
                    }

                    return Party;
                }
                catch
                {
                    Party = null;
                    return null;
                }
            }
        }

        public static void Clear()
        {
            lock (Sync)
            {
                Party = null;
                Hero = null;
                Clan = null;
                CharacterId = "";
            }
        }
    }

}



namespace MultiplayerCampaignRebuildLayer
{
    internal sealed class RemoteCampaignPlayerRecord
    {
        public string ClientId;
        public string DisplayName;
        public string HeroId;
        public string ClanId;
        public string PartyId;
    }

    internal static class RemoteCampaignPlayerRegistry
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, RemoteCampaignPlayerRecord> Records =
            new Dictionary<string, RemoteCampaignPlayerRecord>(StringComparer.Ordinal);

        public static bool TryGet(string clientId, out RemoteCampaignPlayerRecord record)
        {
            lock (Sync)
            {
                return Records.TryGetValue(clientId ?? "", out record);
            }
        }

        public static void Set(RemoteCampaignPlayerRecord record)
        {
            if (record == null || string.IsNullOrWhiteSpace(record.ClientId) ||
                string.IsNullOrWhiteSpace(record.HeroId) ||
                string.IsNullOrWhiteSpace(record.ClanId) ||
                string.IsNullOrWhiteSpace(record.PartyId))
                throw new ArgumentException("Remote player entity record is incomplete.");

            lock (Sync)
            {
                Records[record.ClientId] = record;
            }
        }

        public static RemoteCampaignPlayerRecord[] Snapshot()
        {
            lock (Sync)
            {
                RemoteCampaignPlayerRecord[] result =
                    new RemoteCampaignPlayerRecord[Records.Count];
                Records.Values.CopyTo(result, 0);
                return result;
            }
        }

        public static string Serialize()
        {
            lock (Sync)
            {
                using (MemoryStream stream = new MemoryStream())
                using (System.IO.BinaryWriter writer = new System.IO.BinaryWriter(stream, Encoding.UTF8, true))
                {
                    writer.Write(1);
                    writer.Write(Records.Count);
                    foreach (RemoteCampaignPlayerRecord record in Records.Values)
                    {
                        writer.Write(record.ClientId ?? "");
                        writer.Write(record.DisplayName ?? "Player");
                        writer.Write(record.HeroId ?? "");
                        writer.Write(record.ClanId ?? "");
                        writer.Write(record.PartyId ?? "");
                    }
                    writer.Flush();
                    return Convert.ToBase64String(stream.ToArray());
                }
            }
        }

        public static void Deserialize(string encoded)
        {
            Dictionary<string, RemoteCampaignPlayerRecord> parsed =
                new Dictionary<string, RemoteCampaignPlayerRecord>(StringComparer.Ordinal);

            if (!string.IsNullOrWhiteSpace(encoded))
            {
                byte[] bytes = Convert.FromBase64String(encoded);
                using (MemoryStream stream = new MemoryStream(bytes))
                using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8, true))
                {
                    int version = reader.ReadInt32();
                    if (version != 1)
                        throw new InvalidDataException("Unsupported remote-player registry version.");

                    int count = reader.ReadInt32();
                    if (count < 0 || count > 1)
                        throw new InvalidDataException("The LAN campaign supports one remote player.");

                    for (int i = 0; i < count; i++)
                    {
                        RemoteCampaignPlayerRecord record = new RemoteCampaignPlayerRecord
                        {
                            ClientId = reader.ReadString(),
                            DisplayName = reader.ReadString(),
                            HeroId = reader.ReadString(),
                            ClanId = reader.ReadString(),
                            PartyId = reader.ReadString()
                        };

                        if (string.IsNullOrWhiteSpace(record.ClientId) ||
                            string.IsNullOrWhiteSpace(record.HeroId) ||
                            string.IsNullOrWhiteSpace(record.ClanId) ||
                            string.IsNullOrWhiteSpace(record.PartyId))
                            throw new InvalidDataException("A saved remote-player record is incomplete.");

                        parsed[record.ClientId] = record;
                    }

                    if (stream.Position != stream.Length)
                        throw new InvalidDataException("Unexpected trailing data in remote-player registry.");
                }
            }

            lock (Sync)
            {
                Records.Clear();
                foreach (KeyValuePair<string, RemoteCampaignPlayerRecord> pair in parsed)
                    Records[pair.Key] = pair.Value;
            }
        }

        public static void Clear()
        {
            lock (Sync)
            {
                Records.Clear();
            }
        }
    }

    internal static class MpcHostPlayerEntityFactory
    {
        public static bool TryCreateOrRestore(
            string clientId,
            string displayName,
            out RemoteCampaignPlayerRecord record,
            out string error)
        {
            record = null;
            error = null;

            if (Campaign.Current == null || Hero.MainHero == null ||
                MobileParty.MainParty == null)
            {
                error = "The host campaign is not ready.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(clientId) || clientId.Length > 128)
            {
                error = "The client identity is invalid.";
                return false;
            }

            RemoteCampaignPlayerRecord saved;
            if (RemoteCampaignPlayerRegistry.TryGet(clientId, out saved))
            {
                Hero savedHero = Hero.Find(saved.HeroId);
                Clan savedClan = Clan.FindFirst(c => c != null && c.StringId == saved.ClanId);
                MobileParty savedParty = FindParty(saved.PartyId);

                if (savedHero != null && savedClan != null && savedParty != null &&
                    savedHero.Clan == savedClan && savedClan.Leader == savedHero &&
                    savedParty.LeaderHero == savedHero)
                {
                    saved.DisplayName = NetworkUtilities.SafeName(displayName);
                    RemoteCampaignPlayerRegistry.Set(saved);
                    record = saved;
                    ApplyHumanControl(savedParty);
                    return true;
                }
            }

            Clan clan = null;
            Hero hero = null;
            MobileParty party = null;

            try
            {
                CharacterObject hostTemplate = CharacterObject.PlayerCharacter;
                if (hostTemplate == null || hostTemplate.Culture == null)
                {
                    error = "The host's character template is unavailable.";
                    return false;
                }

                CultureObject culture = hostTemplate.Culture;
                Settlement home = FindHome(culture);
                if (home == null)
                {
                    error = "No suitable town exists for the joining player.";
                    return false;
                }

                CharacterObject template = FindLordTemplate(culture, hostTemplate.IsFemale);
                if (template == null)
                {
                    error = "No lord template is available for the host's culture.";
                    return false;
                }

                string suffix = StableSuffix(clientId);
                string clanId = "mcc_lan_clan_" + suffix;
                int collision = 1;
                while (Clan.FindFirst(c => c != null && c.StringId == clanId) != null)
                {
                    clanId = "mcc_lan_clan_" + suffix + "_" + collision.ToString();
                    collision++;
                }

                clan = Clan.CreateClan(clanId);
                string cleanName = NetworkUtilities.SafeName(displayName);
                TextObject clanName = new TextObject(cleanName + "'s Clan");
                clan.ChangeClanName(clanName, clanName);
                clan.Culture = culture;
                clan.Banner = Banner.CreateRandomClanBanner(
                    Math.Abs(clientId.GetHashCode()) + 1
                );
                clan.IsNoble = true;
                clan.SetInitialHomeSettlement(home);
                clan.CalculateMidSettlement();

                hero = HeroCreator.CreateSpecialHero(
                    template,
                    home,
                    clan,
                    null,
                    25
                );

                if (hero == null)
                    throw new InvalidOperationException("HeroCreator returned null.");

                TextObject heroName = new TextObject(cleanName);
                hero.SetName(heroName, heroName);
                hero.SetNewOccupation((Occupation)3);
                clan.SetLeader(hero);
                hero.SetHasMet();

                party = MobilePartyHelper.SpawnLordParty(hero, home);
                if (party == null)
                    throw new InvalidOperationException("SpawnLordParty returned null.");

                ApplyHumanControl(party);
                try
                {
                    if (party.Party != null)
                        party.Party.SetCustomName(new TextObject(cleanName));
                }
                catch
                {
                }

                record = new RemoteCampaignPlayerRecord
                {
                    ClientId = clientId,
                    DisplayName = cleanName,
                    HeroId = hero.StringId,
                    ClanId = clan.StringId,
                    PartyId = party.StringId
                };

                RemoteCampaignPlayerRegistry.Set(record);
                HostConsole.WriteLine(
                    "[MultiplayerCampaign] Created guest entities: hero=" +
                    record.HeroId + ", clan=" + record.ClanId +
                    ", party=" + record.PartyId
                );
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                HostConsole.WriteLine("[!] Guest entity creation failed: " + ex);
                return false;
            }
        }

        public static void ApplyHumanControl(MobileParty party)
        {
            if (party == null || !party.IsActive || party.Ai == null)
                return;

            party.Ai.SetDoNotMakeNewDecisions(true);
            party.Ai.SetInitiative(0f, 0f, 8760f);
        }

        private static MobileParty FindParty(string partyId)
        {
            if (string.IsNullOrWhiteSpace(partyId))
                return null;

            foreach (MobileParty candidate in MobileParty.All)
            {
                if (candidate != null &&
                    string.Equals(candidate.StringId, partyId, StringComparison.Ordinal))
                    return candidate;
            }

            return null;
        }

        private static Settlement FindHome(CultureObject culture)
        {
            Settlement fallback = null;
            foreach (Settlement settlement in Settlement.All)
            {
                if (settlement == null || !settlement.IsTown)
                    continue;

                if (fallback == null)
                    fallback = settlement;

                if (settlement.Culture == culture)
                    return settlement;
            }

            if (fallback != null)
                return fallback;

            foreach (Settlement settlement in Settlement.All)
            {
                if (settlement != null)
                    return settlement;
            }

            return null;
        }

        private static CharacterObject FindLordTemplate(CultureObject culture, bool female)
        {
            if (culture == null || culture.LordTemplates == null)
                return null;

            CharacterObject fallback = null;
            foreach (CharacterObject candidate in culture.LordTemplates)
            {
                if (candidate == null)
                    continue;

                if (fallback == null)
                    fallback = candidate;

                if (candidate.IsFemale == female)
                    return candidate;
            }

            return fallback;
        }

        private static string StableSuffix(string value)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(value ?? ""));
                StringBuilder builder = new StringBuilder(16);
                for (int i = 0; i < 6; i++)
                    builder.Append(hash[i].ToString("x2"));
                return builder.ToString();
            }
        }
    }
}


namespace MultiplayerCampaignRebuildLayer
{
    internal static class MpcClientMapMotion
    {
        private sealed class Track
        {
            public Vec2 Target;
            public Vec2 Velocity;
            public bool OnLand;
            public bool Gliding;
        }

        private static readonly Dictionary<MobileParty, Track> Tracks =
            new Dictionary<MobileParty, Track>();
        private static readonly List<MobileParty> Gliding =
            new List<MobileParty>();

        private static float _snapshotInterval = 0.25f;

        public static void Place(
            MobileParty party,
            float x,
            float y,
            bool onLand)
        {
            if (party == null || !party.IsActive ||
                float.IsNaN(x) || float.IsInfinity(x) ||
                float.IsNaN(y) || float.IsInfinity(y))
                return;

            Vec2 target = new Vec2(x, y);
            CampaignVec2 current = party.Position;
            Vec2 currentVector = current.ToVec2();
            Vec2 delta = target - currentVector;
            float distance = delta.Length;

            Track track;
            if (!Tracks.TryGetValue(party, out track))
            {
                track = new Track();
                Tracks[party] = track;
            }

            track.Target = target;
            track.OnLand = onLand;

            if (distance < 0.0001f)
            {
                track.Velocity = Vec2.Zero;
                return;
            }

            if (distance > 5f || !party.IsVisible ||
                party.CurrentSettlement != null || party.MapEvent != null)
            {
                party.Position = new CampaignVec2(target, onLand);
                track.Velocity = Vec2.Zero;
                track.Gliding = false;
                Gliding.Remove(party);
                return;
            }

            track.Velocity = delta / _snapshotInterval;
            if (!track.Gliding)
            {
                track.Gliding = true;
                Gliding.Add(party);
            }
        }

        public static void Tick(float dt)
        {
            float safeDt = Math.Max(0f, Math.Min(0.25f, dt));
            if (Gliding.Count == 0 || safeDt <= 0f)
                return;

            for (int i = Gliding.Count - 1; i >= 0; i--)
            {
                MobileParty party = Gliding[i];
                Track track;

                if (party == null || !party.IsActive ||
                    !Tracks.TryGetValue(party, out track))
                {
                    if (party != null)
                        Tracks.Remove(party);

                    Gliding.RemoveAt(i);
                    continue;
                }

                CampaignVec2 current = party.Position;
                Vec2 position = current.ToVec2();
                Vec2 delta = track.Target - position;
                float distance = delta.Length;
                float step = track.Velocity.Length * safeDt;

                if (step <= 0f || distance <= step ||
                    party.CurrentSettlement != null || party.MapEvent != null)
                {
                    party.Position = new CampaignVec2(track.Target, track.OnLand);
                    track.Gliding = false;
                    Gliding.RemoveAt(i);
                }
                else
                {
                    party.Position = new CampaignVec2(
                        position + delta.Normalized() * step,
                        track.OnLand
                    );
                }
            }
        }

        public static void Clear()
        {
            Tracks.Clear();
            Gliding.Clear();
        }
    }

    internal static class MpcClientWorldPartyMirror
    {
        public static void Apply(PlayerSyncState state)
        {
            if (Campaign.Current == null || state == null ||
                string.IsNullOrWhiteSpace(state.Id))
                return;

            MobileParty party = null;

            if (state.Id.StartsWith("party:", StringComparison.Ordinal))
            {
                party = FindParty(state.Id.Substring("party:".Length));
            }
            else if (string.Equals(
                state.Id,
                MpcSession.Id,
                StringComparison.Ordinal))
            {
                Hero localHero = Hero.Find(MpcSession.HostHeroId);
                party = localHero != null ? localHero.PartyBelongedTo : null;
            }

            if (party == null)
                return;

            MpcClientMapMotion.Place(
                party,
                state.X,
                state.Y,
                true
            );
        }

        private static MobileParty FindParty(string partyId)
        {
            if (string.IsNullOrWhiteSpace(partyId))
                return null;

            foreach (MobileParty candidate in MobileParty.All)
            {
                if (candidate != null &&
                    string.Equals(candidate.StringId, partyId, StringComparison.Ordinal))
                    return candidate;
            }

            return null;
        }
    }
}


namespace MultiplayerCampaignRebuildLayer
{
    internal sealed class MpcTroopStackData
    {
        public string CharacterId;
        public int Number;
        public int Wounded;
        public int Xp;
    }

    internal sealed class MpcPartyRosterData
    {
        public string PartyId;
        public string Name;
        public string ClanId;
        public string OwnerId;
        public string HomeId;
        public float X;
        public float Y;
        public readonly List<MpcTroopStackData> Troops =
            new List<MpcTroopStackData>();
    }

    internal static class MpcPartyRosterCodec
    {
        private const string Magic = "MPCROSTER1";
        private const int MaxPacketLength = 256 * 1024;
        private const int MaxTroopTypes = 2048;

        public static byte[] Encode(MobileParty party)
        {
            if (party == null || !party.IsActive ||
                party.MemberRoster == null ||
                string.IsNullOrWhiteSpace(party.StringId))
                return null;

            CampaignVec2 position = party.Position;
            if (!NetworkUtilities.IsValidPosition(position.X, position.Y))
                return null;

            MpcPartyRosterData data = new MpcPartyRosterData
            {
                PartyId = party.StringId,
                Name = party.Name != null ? party.Name.ToString() : "Party",
                ClanId = party.ActualClan != null
                    ? party.ActualClan.StringId
                    : (party.Owner != null && party.Owner.Clan != null
                        ? party.Owner.Clan.StringId
                        : ""),
                OwnerId = party.Owner != null ? party.Owner.StringId : "",
                HomeId = party.HomeSettlement != null
                    ? party.HomeSettlement.StringId
                    : "",
                X = position.X,
                Y = position.Y
            };

            for (int i = 0; i < party.MemberRoster.Count; i++)
            {
                TroopRosterElement element = party.MemberRoster.GetElementCopyAtIndex(i);
                if (element.Character == null ||
                    element.Character.IsHero ||
                    element.Number <= 0)
                    continue;

                data.Troops.Add(new MpcTroopStackData
                {
                    CharacterId = element.Character.StringId,
                    Number = Math.Max(0, Math.Min(10000, element.Number)),
                    Wounded = Math.Max(0, Math.Min(10000, element.WoundedNumber)),
                    Xp = Math.Max(0, element.Xp)
                });

                if (data.Troops.Count >= MaxTroopTypes)
                    break;
            }

            using (MemoryStream stream = new MemoryStream())
            using (System.IO.BinaryWriter writer =
                new System.IO.BinaryWriter(stream, Encoding.UTF8, true))
            {
                writer.Write(Magic);
                writer.Write(data.PartyId ?? "");
                writer.Write(data.Name ?? "Party");
                writer.Write(data.ClanId ?? "");
                writer.Write(data.OwnerId ?? "");
                writer.Write(data.HomeId ?? "");
                writer.Write(data.X);
                writer.Write(data.Y);
                writer.Write(data.Troops.Count);

                for (int i = 0; i < data.Troops.Count; i++)
                {
                    MpcTroopStackData troop = data.Troops[i];
                    writer.Write(troop.CharacterId ?? "");
                    writer.Write(troop.Number);
                    writer.Write(troop.Wounded);
                    writer.Write(troop.Xp);
                }

                writer.Flush();
                byte[] result = stream.ToArray();
                return result.Length <= MaxPacketLength ? result : null;
            }
        }

        public static bool TryDecode(
            byte[] payload,
            out MpcPartyRosterData data)
        {
            data = null;

            if (payload == null || payload.Length == 0 ||
                payload.Length > MaxPacketLength)
                return false;

            try
            {
                using (MemoryStream stream = new MemoryStream(payload))
                using (System.IO.BinaryReader reader =
                    new System.IO.BinaryReader(stream, Encoding.UTF8, true))
                {
                    if (reader.ReadString() != Magic)
                        return false;

                    MpcPartyRosterData parsed = new MpcPartyRosterData
                    {
                        PartyId = reader.ReadString(),
                        Name = reader.ReadString(),
                        ClanId = reader.ReadString(),
                        OwnerId = reader.ReadString(),
                        HomeId = reader.ReadString(),
                        X = reader.ReadSingle(),
                        Y = reader.ReadSingle()
                    };

                    if (string.IsNullOrWhiteSpace(parsed.PartyId) ||
                        parsed.PartyId.Length > 256 ||
                        parsed.Name.Length > 128 ||
                        parsed.ClanId.Length > 256 ||
                        parsed.OwnerId.Length > 256 ||
                        parsed.HomeId.Length > 256 ||
                        !NetworkUtilities.IsValidPosition(parsed.X, parsed.Y))
                        return false;

                    int count = reader.ReadInt32();
                    if (count < 0 || count > MaxTroopTypes)
                        return false;

                    for (int i = 0; i < count; i++)
                    {
                        MpcTroopStackData troop = new MpcTroopStackData
                        {
                            CharacterId = reader.ReadString(),
                            Number = reader.ReadInt32(),
                            Wounded = reader.ReadInt32(),
                            Xp = reader.ReadInt32()
                        };

                        if (string.IsNullOrWhiteSpace(troop.CharacterId) ||
                            troop.CharacterId.Length > 256 ||
                            troop.Number < 0 || troop.Number > 10000 ||
                            troop.Wounded < 0 || troop.Wounded > troop.Number ||
                            troop.Xp < 0)
                            return false;

                        parsed.Troops.Add(troop);
                    }

                    if (stream.Position != stream.Length)
                        return false;

                    data = parsed;
                    return true;
                }
            }
            catch
            {
                data = null;
                return false;
            }
        }

        public static int ComputeHash(MobileParty party)
        {
            if (party == null || party.MemberRoster == null)
                return 0;

            unchecked
            {
                int hash = 17;
                for (int i = 0; i < party.MemberRoster.Count; i++)
                {
                    TroopRosterElement element = party.MemberRoster.GetElementCopyAtIndex(i);
                    if (element.Character == null || element.Character.IsHero)
                        continue;

                    hash = hash * 31 + element.Character.StringId.GetHashCode();
                    hash = hash * 31 + element.Number;
                    hash = hash * 31 + element.WoundedNumber;
                    hash = hash * 31 + element.Xp;
                }

                hash = hash * 31 + (party.ActualClan != null
                    ? party.ActualClan.StringId.GetHashCode()
                    : 0);

                return hash;
            }
        }
    }

    internal static class MpcClientPartyRosterMirror
    {
        private static readonly ConcurrentQueue<MpcPartyRosterData> Pending =
            new ConcurrentQueue<MpcPartyRosterData>();

        private static readonly Dictionary<string, MpcPartyRosterData> Deferred =
            new Dictionary<string, MpcPartyRosterData>(StringComparer.Ordinal);

        private static int _created;
        private static int _updated;
        private static int _failed;

        public static void Enqueue(byte[] payload)
        {
            MpcPartyRosterData data;
            if (MpcPartyRosterCodec.TryDecode(payload, out data) && data != null)
                Pending.Enqueue(data);
        }

        public static void Flush()
        {
            if (Campaign.Current == null)
                return;

            int processed = 0;
            while (processed < 256 && Pending.TryDequeue(out MpcPartyRosterData data))
            {
                processed++;
                if (data == null)
                    continue;

                try
                {
                    if (!Apply(data))
                        Deferred[data.PartyId] = data;
                }
                catch (Exception ex)
                {
                    _failed++;
                    if (_failed <= 5)
                        HostConsole.WriteLine("[!] Could not mirror party roster " +
                            data.PartyId + ": " + ex.Message);
                }
            }

            if (Deferred.Count == 0)
                return;

            List<string> resolved = new List<string>();
            foreach (KeyValuePair<string, MpcPartyRosterData> item in Deferred)
            {
                try
                {
                    if (Apply(item.Value))
                        resolved.Add(item.Key);
                }
                catch (Exception ex)
                {
                    _failed++;
                    if (_failed <= 5)
                        HostConsole.WriteLine("[!] Deferred party mirror failed " +
                            item.Key + ": " + ex.Message);
                }
            }

            for (int i = 0; i < resolved.Count; i++)
                Deferred.Remove(resolved[i]);
        }

        private static bool Apply(MpcPartyRosterData data)
        {
            if (data == null || Campaign.Current == null)
                return false;

            MobileParty party = FindParty(data.PartyId);
            if (party == null)
            {
                if (data.Troops.Count == 0)
                    return false;

                party = Create(data);
                if (party == null)
                    return false;

                _created++;
            }

            SyncTroops(party.MemberRoster, data.Troops);
            MpcClientMapMotion.Place(party, data.X, data.Y, true);

            if (_updated < int.MaxValue)
                _updated++;

            return true;
        }

        private static MobileParty FindParty(string partyId)
        {
            if (string.IsNullOrWhiteSpace(partyId))
                return null;

            foreach (MobileParty candidate in MobileParty.All)
            {
                if (candidate != null &&
                    string.Equals(candidate.StringId, partyId, StringComparison.Ordinal))
                    return candidate;
            }

            return null;
        }

        private static MobileParty Create(MpcPartyRosterData data)
        {
            Clan clan = FindClan(data.ClanId);
            if (clan == null)
                return null;

            Hero owner = string.IsNullOrWhiteSpace(data.OwnerId)
                ? null
                : Hero.Find(data.OwnerId);

            Settlement home = FindSettlement(data.HomeId);
            if (home == null)
                home = clan.HomeSettlement;

            if (home == null)
                return null;

            TroopRoster roster = TroopRoster.CreateDummyTroopRoster();
            for (int i = 0; i < data.Troops.Count; i++)
            {
                MpcTroopStackData stack = data.Troops[i];
                CharacterObject character =
                    MBObjectManager.Instance.GetObject<CharacterObject>(stack.CharacterId);

                if (character == null || character.IsHero)
                    continue;

                roster.AddToCounts(
                    character,
                    stack.Number,
                    false,
                    stack.Wounded,
                    stack.Xp,
                    true,
                    -1
                );
            }

            if (roster.TotalManCount <= 0)
                return null;

            MobileParty created =
                TaleWorlds.CampaignSystem.Party.PartyComponents.CustomPartyComponent
                    .CreateCustomPartyWithTroopRoster(
                        new CampaignVec2(new Vec2(data.X, data.Y), true),
                        0f,
                        home,
                        new TextObject(string.IsNullOrWhiteSpace(data.Name) ? "Party" : data.Name),
                        clan,
                        roster,
                        TroopRoster.CreateDummyTroopRoster(),
                        owner,
                        "",
                        "",
                        4f,
                        false
                    );

            if (created == null)
                return null;

            Rename(created, data.PartyId);

            try
            {
                if (created.Ai != null)
                    created.Ai.SetDoNotMakeNewDecisions(true);
            }
            catch
            {
            }

            return created;
        }

        private static void SyncTroops(
            TroopRoster roster,
            List<MpcTroopStackData> target)
        {
            if (roster == null || target == null)
                return;

            Dictionary<CharacterObject, MpcTroopStackData> desired =
                new Dictionary<CharacterObject, MpcTroopStackData>();

            for (int i = 0; i < target.Count; i++)
            {
                MpcTroopStackData stack = target[i];
                CharacterObject character =
                    MBObjectManager.Instance.GetObject<CharacterObject>(stack.CharacterId);

                if (character == null || character.IsHero)
                    continue;

                desired[character] = stack;
            }

            HashSet<CharacterObject> existing =
                new HashSet<CharacterObject>();

            for (int i = roster.Count - 1; i >= 0; i--)
            {
                TroopRosterElement element = roster.GetElementCopyAtIndex(i);
                if (element.Character == null || element.Character.IsHero)
                    continue;

                existing.Add(element.Character);

                MpcTroopStackData targetStack;
                if (desired.TryGetValue(element.Character, out targetStack))
                {
                    int numberDelta = targetStack.Number - element.Number;
                    int woundedDelta = targetStack.Wounded - element.WoundedNumber;
                    int xpDelta = targetStack.Xp - element.Xp;

                    if (numberDelta != 0 || woundedDelta != 0 || xpDelta != 0)
                    {
                        roster.AddToCounts(
                            element.Character,
                            numberDelta,
                            false,
                            woundedDelta,
                            xpDelta,
                            true,
                            -1
                        );
                    }
                }
                else
                {
                    roster.AddToCounts(
                        element.Character,
                        -element.Number,
                        false,
                        -element.WoundedNumber,
                        -element.Xp,
                        true,
                        -1
                    );
                }
            }

            foreach (KeyValuePair<CharacterObject, MpcTroopStackData> item in desired)
            {
                if (existing.Contains(item.Key))
                    continue;

                roster.AddToCounts(
                    item.Key,
                    item.Value.Number,
                    false,
                    item.Value.Wounded,
                    item.Value.Xp,
                    true,
                    -1
                );
            }
        }

        private static Clan FindClan(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;

            foreach (Clan clan in Clan.All)
            {
                if (clan != null &&
                    string.Equals(clan.StringId, id, StringComparison.Ordinal))
                    return clan;
            }

            return null;
        }

        private static Settlement FindSettlement(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;

            foreach (Settlement settlement in Settlement.All)
            {
                if (settlement != null &&
                    string.Equals(settlement.StringId, id, StringComparison.Ordinal))
                    return settlement;
            }

            return null;
        }

        private static void Rename(MobileParty party, string id)
        {
            Type type = party.GetType();
            while (type != null)
            {
                PropertyInfo property = type.GetProperty(
                    "StringId",
                    BindingFlags.DeclaredOnly |
                    BindingFlags.Instance |
                    BindingFlags.Public |
                    BindingFlags.NonPublic
                );

                if (property != null && property.GetSetMethod(true) != null)
                {
                    property.GetSetMethod(true).Invoke(party, new object[] { id });
                    return;
                }

                FieldInfo field = type.GetField(
                    "<StringId>k__BackingField",
                    BindingFlags.DeclaredOnly |
                    BindingFlags.Instance |
                    BindingFlags.NonPublic
                );

                if (field != null)
                {
                    field.SetValue(party, id);
                    return;
                }

                type = type.BaseType;
            }

            throw new InvalidOperationException("Could not preserve the host party StringId.");
        }

        public static void Clear()
        {
            while (Pending.TryDequeue(out _))
            {
            }

            Deferred.Clear();
            _created = 0;
            _updated = 0;
            _failed = 0;
        }
    }
}
