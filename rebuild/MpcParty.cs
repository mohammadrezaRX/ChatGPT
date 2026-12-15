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
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.CharacterCreationContent;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Siege;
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
            if (Campaign.Current == null || !MultiplayerSessionState.IsClient)
                return null;

            string characterId = MpcSession.Id;
            string heroId = MpcSession.HostHeroId;
            string clanId = MpcSession.HostClanId;
            string partyId = MpcSession.HostPartyId;

            if (string.IsNullOrWhiteSpace(characterId) ||
                string.IsNullOrWhiteSpace(heroId) ||
                string.IsNullOrWhiteSpace(clanId) ||
                string.IsNullOrWhiteSpace(partyId))
                return null;

            lock (Sync)
            {
                try
                {
                    TaleWorlds.CampaignSystem.Hero resolvedHero =
                        TaleWorlds.CampaignSystem.Hero.Find(heroId);
                    TaleWorlds.CampaignSystem.Clan resolvedClan =
                        TaleWorlds.CampaignSystem.Clan.FindFirst(
                            c => c != null &&
                                 string.Equals(c.StringId, clanId, StringComparison.Ordinal));
                    MobileParty resolvedParty =
                        resolvedHero != null ? resolvedHero.PartyBelongedTo : null;

                    // The host save already contains this guest's authoritative entities.
                    // Never create a second client-only Hero/Clan/MobileParty.
                    if (resolvedHero == null ||
                        resolvedClan == null ||
                        resolvedParty == null ||
                        !resolvedParty.IsActive ||
                        !string.Equals(resolvedParty.StringId, partyId, StringComparison.Ordinal) ||
                        resolvedHero.Clan != resolvedClan ||
                        resolvedClan.Leader != resolvedHero ||
                        resolvedParty.LeaderHero != resolvedHero ||
                        resolvedHero != TaleWorlds.CampaignSystem.Hero.MainHero ||
                        resolvedParty != MobileParty.MainParty)
                    {
                        Hero = null;
                        Clan = null;
                        Party = null;
                        CharacterId = "";
                        return null;
                    }

                    // Reassert map visibility after the transferred save is rebound locally.
                    resolvedParty.IsVisible = true;

                    Hero = resolvedHero;
                    Clan = resolvedClan;
                    Party = resolvedParty;
                    CharacterId = characterId;
                    return Party;
                }
                catch
                {
                    Hero = null;
                    Clan = null;
                    Party = null;
                    CharacterId = "";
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
            string characterProfileData,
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

            GuestCharacterProfile profile;
            if (!TryReadCharacterProfile(characterProfileData, out profile, out error))
                return false;

            RemoteCampaignPlayerRecord saved;
            if (RemoteCampaignPlayerRegistry.TryGet(clientId, out saved))
            {
                Hero savedHero = Hero.Find(saved.HeroId);
                Clan savedClan = Clan.FindFirst(c => c != null && c.StringId == saved.ClanId);
                MobileParty savedParty = FindParty(saved.PartyId);

                if (savedHero != null && savedClan != null && savedParty != null &&
                    savedHero.IsAlive && savedParty.IsActive &&
                    savedHero.Clan == savedClan && savedClan.Leader == savedHero &&
                    savedHero.PartyBelongedTo == savedParty &&
                    savedParty.LeaderHero == savedHero)
                {
                    saved.DisplayName = NetworkUtilities.SafeName(displayName);
                    RemoteCampaignPlayerRegistry.Set(saved);
                    record = saved;
                    ApplyHumanControl(savedParty);
                    return true;
                }

                // Never create a second Hero/Clan/Party if the persistent identity
                // record exists but no longer points to a valid campaign entity.
                error = "The saved guest Hero/Clan/Party record is no longer valid. Refusing to create duplicate campaign entities.";
                return false;
            }

            Clan clan = null;
            Hero hero = null;
            MobileParty party = null;

            try
            {
                CultureObject culture = null;
                foreach (CultureObject candidate in MBObjectManager.Instance.GetObjectTypeList<CultureObject>())
                {
                    if (candidate != null &&
                        string.Equals(candidate.StringId, profile.CultureId, StringComparison.Ordinal))
                    {
                        culture = candidate;
                        break;
                    }
                }

                if (culture == null || culture.LordTemplates == null)
                {
                    error = "The selected character culture is unavailable in the host campaign: " + profile.CultureId;
                    return false;
                }

                Settlement home = FindHome(culture);
                if (home == null)
                {
                    error = "No suitable town exists for the joining player's culture.";
                    return false;
                }

                CharacterObject template = FindLordTemplate(culture, profile.IsFemale);
                if (template == null)
                {
                    error = "No lord template is available for the selected culture and gender.";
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
                string cleanName = NetworkUtilities.SafeName(profile.Name);
                if (string.IsNullOrWhiteSpace(cleanName))
                    cleanName = NetworkUtilities.SafeName(displayName);

                TextObject clanName = new TextObject(
                    string.IsNullOrWhiteSpace(profile.ClanName)
                        ? cleanName + "'s Clan"
                        : NetworkUtilities.SafeName(profile.ClanName)
                );
                clan.ChangeClanName(clanName, clanName);
                clan.Culture = culture;
                int bannerSeed = (int)(
                    Math.Abs((long)clientId.GetHashCode()) % int.MaxValue
                ) + 1;
                clan.Banner = Banner.CreateRandomClanBanner(bannerSeed);
                if (!string.IsNullOrWhiteSpace(profile.BannerCode))
                {
                    try
                    {
                        clan.Banner = new Banner(profile.BannerCode);
                    }
                    catch (Exception bannerError)
                    {
                        HostConsole.WriteLine("[!] Guest banner profile could not be restored; using generated banner: " + bannerError.Message);
                    }
                }
                clan.IsNoble = true;
                clan.SetInitialHomeSettlement(home);
                clan.CalculateMidSettlement();

                hero = HeroCreator.CreateSpecialHero(
                    template,
                    home,
                    clan,
                    null,
                    profile.Age
                );

                if (hero == null)
                    throw new InvalidOperationException("HeroCreator returned null.");

                ApplyCharacterProfile(hero, profile);

                TextObject heroName = new TextObject(cleanName);
                hero.SetName(heroName, heroName);
                hero.SetNewOccupation((Occupation)3);
                // NativeCoop activates the player hero before spawning its campaign party.
                // Resolve the enum/method reflectively because the Bannerlord 1.3.4
                // reference assemblies do not expose CharacterStates in the same namespace.
                ActivateHero(hero);
                clan.SetLeader(hero);
                hero.SetHasMet();

                party = MobilePartyHelper.SpawnLordParty(hero, home);
                if (party == null)
                    throw new InvalidOperationException("SpawnLordParty returned null.");

                // SpawnLordParty builds a normal lord party with its template's default troops.
                // This is a player-controlled character party, so keep the Hero and remove the
                // generated non-hero garrison instead of silently giving the guest 50+ soldiers.
                ClearSpawnedNonHeroTroops(party);

                if (!hero.IsAlive || hero.Clan != clan || clan.Leader != hero ||
                    hero.PartyBelongedTo != party || party.LeaderHero != hero ||
                    !party.IsActive)
                    throw new InvalidOperationException(
                        "The guest Hero/Clan/MobileParty relationship failed post-spawn validation."
                    );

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
                RollbackPartialCreation(party, hero, clan);
                HostConsole.WriteLine("[!] Guest entity creation failed: " + ex);
                return false;
            }
        }

        private static void RollbackPartialCreation(
            MobileParty party,
            Hero hero,
            Clan clan)
        {
            // Use Bannerlord's own destruction actions when available. Reflection
            // keeps this compatible with the supported game assemblies.
            try
            {
                if (party != null)
                {
                    object partyTarget = party.Party != null ? (object)party.Party : party;
                    TryInvokeDestroyAction(
                        "TaleWorlds.CampaignSystem.Actions.DestroyPartyAction",
                        partyTarget);
                }
            }
            catch
            {
            }

            try
            {
                if (hero != null)
                    TryInvokeDestroyAction(
                        "TaleWorlds.CampaignSystem.Actions.DestroyHeroAction",
                        hero);
            }
            catch
            {
            }

            try
            {
                if (clan != null)
                    TryInvokeDestroyAction(
                        "TaleWorlds.CampaignSystem.Actions.DestroyClanAction",
                        clan);
            }
            catch
            {
            }
        }

        private static bool TryInvokeDestroyAction(
            string actionTypeName,
            object target)
        {
            if (target == null)
                return false;

            Type actionType = AccessTools.TypeByName(actionTypeName);
            if (actionType == null)
                return false;

            MethodInfo[] methods = actionType.GetMethods(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (!string.Equals(method.Name, "Apply", StringComparison.Ordinal))
                    continue;

                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length != 1 ||
                    !parameters[0].ParameterType.IsInstanceOfType(target))
                    continue;

                method.Invoke(null, new object[] { target });
                return true;
            }

            return false;
        }

        private sealed class GuestCharacterProfile
        {
            public string Name;
            public string ClanName;
            public string CultureId;
            public string BannerCode;
            public string BattleEquipmentCode;
            public string CivilianEquipmentCode;
            public int Age;
            public int Level;
            public bool IsFemale;
            public CharacterCode FaceCode;
            public int UnspentFocusPoints;
            public int UnspentAttributePoints;
            public readonly Dictionary<string, int> Attributes = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> Skills = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> Focuses = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        private static bool TryReadCharacterProfile(
            string encoded,
            out GuestCharacterProfile profile,
            out string error)
        {
            profile = null;
            error = null;

            if (string.IsNullOrWhiteSpace(encoded) ||
                encoded.Length > 512 * 1024 ||
                !(encoded.StartsWith("MPC_PROFILE_2:", StringComparison.Ordinal) ||
                  encoded.StartsWith("MPC_PROFILE_3:", StringComparison.Ordinal)))
            {
                error = "The client did not provide a valid saved character profile.";
                return false;
            }

            try
            {
                const string prefix = "MPC_PROFILE_";
                int separator = encoded.IndexOf(':');
                if (separator <= prefix.Length)
                    throw new InvalidDataException("Character profile prefix is malformed.");

                byte[] bytes = Convert.FromBase64String(encoded.Substring(separator + 1));
                if (bytes.Length == 0 || bytes.Length > 384 * 1024)
                    throw new InvalidDataException("Character profile payload size is invalid.");

                GuestCharacterProfile parsed = new GuestCharacterProfile();
                using (MemoryStream stream = new MemoryStream(bytes))
                using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8, true))
                {
                    int version = reader.ReadInt32();
                    if (version != 2 && version != 3)
                        throw new InvalidDataException("Unsupported character profile version.");

                    parsed.Name = reader.ReadString();
                    parsed.ClanName = version >= 3 ? reader.ReadString() : parsed.Name + "'s Clan";
                    parsed.CultureId = reader.ReadString();
                    parsed.Age = Math.Max(18, Math.Min(60, reader.ReadInt32()));
                    parsed.IsFemale = reader.ReadBoolean();
                    string characterCode = reader.ReadString();
                    parsed.BannerCode = reader.ReadString();
                    parsed.BattleEquipmentCode = reader.ReadString();
                    parsed.CivilianEquipmentCode = reader.ReadString();
                    parsed.Level = Math.Max(1, Math.Min(100, reader.ReadInt32()));

                    int attributeCount = reader.ReadInt32();
                    if (attributeCount < 0 || attributeCount > 32)
                        throw new InvalidDataException("Character attribute count is invalid.");

                    for (int i = 0; i < attributeCount; i++)
                    {
                        string id = reader.ReadString();
                        int value = reader.ReadInt32();
                        if (!string.IsNullOrWhiteSpace(id) && value >= 0 && value <= 20)
                            parsed.Attributes[id] = value;
                    }

                    int skillCount = reader.ReadInt32();
                    if (skillCount < 0 || skillCount > 256)
                        throw new InvalidDataException("Character skill count is invalid.");

                    for (int i = 0; i < skillCount; i++)
                    {
                        string id = reader.ReadString();
                        int value = reader.ReadInt32();
                        int focus = reader.ReadInt32();
                        if (!string.IsNullOrWhiteSpace(id))
                        {
                            parsed.Skills[id] = Math.Max(0, Math.Min(300, value));
                            parsed.Focuses[id] = Math.Max(0, Math.Min(5, focus));
                        }
                    }

                    parsed.UnspentFocusPoints = Math.Max(0, Math.Min(100, reader.ReadInt32()));
                    parsed.UnspentAttributePoints = Math.Max(0, Math.Min(100, reader.ReadInt32()));

                    if (stream.Position != stream.Length)
                        throw new InvalidDataException("Unexpected trailing data in character profile.");

                    if (string.IsNullOrWhiteSpace(parsed.Name) ||
                        string.IsNullOrWhiteSpace(parsed.CultureId) ||
                        string.IsNullOrWhiteSpace(characterCode))
                        throw new InvalidDataException("The selected character profile is incomplete.");

                    parsed.FaceCode = CharacterCode.CreateFrom(characterCode);
                    if (parsed.FaceCode == null)
                        throw new InvalidDataException("The selected character's appearance code is invalid.");
                }

                profile = parsed;
                return true;
            }
            catch (Exception ex)
            {
                error = "Could not read the selected character profile: " + ex.Message;
                return false;
            }
        }

        private static void ApplyCharacterProfile(Hero hero, GuestCharacterProfile profile)
        {
            if (hero == null || profile == null || profile.FaceCode == null)
                throw new ArgumentNullException("Character profile is incomplete.");

            CharacterCode face = profile.FaceCode;
            hero.StaticBodyProperties = face.BodyProperties.StaticProperties;
            hero.Weight = face.BodyProperties.Weight;
            hero.Build = face.BodyProperties.Build;
            hero.IsFemale = profile.IsFemale;

            if (hero.CharacterObject != null)
                hero.CharacterObject.Race = face.Race;

            if (!string.IsNullOrWhiteSpace(profile.BattleEquipmentCode))
            {
                Equipment battle = Equipment.CreateFromEquipmentCode(profile.BattleEquipmentCode);
                if (battle != null && hero.BattleEquipment != null)
                    hero.BattleEquipment.FillFrom(battle, false);
            }

            if (!string.IsNullOrWhiteSpace(profile.CivilianEquipmentCode))
            {
                Equipment civilian = Equipment.CreateFromEquipmentCode(profile.CivilianEquipmentCode);
                if (civilian != null && hero.CivilianEquipment != null)
                    hero.CivilianEquipment.FillFrom(civilian, false);
            }

            if (hero.HeroDeveloper != null)
            {
                hero.HeroDeveloper.ClearHero();

                foreach (CharacterAttribute attribute in Game.Current.ObjectManager.GetObjectTypeList<CharacterAttribute>())
                {
                    if (attribute == null)
                        continue;

                    int value;
                    if (profile.Attributes.TryGetValue(attribute.StringId, out value))
                        hero.HeroDeveloper.AddAttribute(attribute, value, false);
                }

                foreach (SkillObject skill in Game.Current.ObjectManager.GetObjectTypeList<SkillObject>())
                {
                    if (skill == null)
                        continue;

                    int value;
                    if (profile.Skills.TryGetValue(skill.StringId, out value))
                        hero.HeroDeveloper.SetInitialSkillLevel(skill, value);

                    int focus;
                    if (profile.Focuses.TryGetValue(skill.StringId, out focus) && focus > 0)
                        hero.HeroDeveloper.AddFocus(skill, focus, false);
                }

                hero.HeroDeveloper.UnspentFocusPoints = profile.UnspentFocusPoints;
                hero.HeroDeveloper.UnspentAttributePoints = profile.UnspentAttributePoints;
            }
        }

        public static void ActivateHero(Hero hero)
        {
            if (hero == null)
                return;

            try
            {
                for (Type type = typeof(Hero); type != null; type = type.BaseType)
                {
                    MethodInfo[] methods = type.GetMethods(
                        BindingFlags.Instance |
                        BindingFlags.Public |
                        BindingFlags.NonPublic |
                        BindingFlags.DeclaredOnly
                    );

                    for (int i = 0; i < methods.Length; i++)
                    {
                        MethodInfo method = methods[i];
                        if (!string.Equals(method.Name, "ChangeState", StringComparison.Ordinal))
                            continue;

                        ParameterInfo[] parameters = method.GetParameters();
                        if (parameters.Length != 1 || !parameters[0].ParameterType.IsEnum)
                            continue;

                        method.Invoke(
                            hero,
                            new object[] { Enum.ToObject(parameters[0].ParameterType, 1) }
                        );
                        return;
                    }
                }

                PropertyInfo stateProperty = typeof(Hero).GetProperty(
                    "State",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
                );

                if (stateProperty != null && stateProperty.PropertyType.IsEnum)
                {
                    MethodInfo setter = stateProperty.GetSetMethod(true);
                    if (setter != null)
                    {
                        setter.Invoke(
                            hero,
                            new object[] { Enum.ToObject(stateProperty.PropertyType, 1) }
                        );
                    }
                }
            }
            catch (Exception ex)
            {
                HostConsole.WriteLine(
                    "[!] Could not explicitly activate the joining Hero: " + ex.Message
                );
            }
        }

        private static void ClearSpawnedNonHeroTroops(MobileParty party)
        {
            if (party == null || party.MemberRoster == null)
                return;

            int generatedTroops = party.MemberRoster.TotalRegulars;
            if (generatedTroops > 0)
                party.MemberRoster.RemoveNumberOfNonHeroTroopsRandomly(generatedTroops);

            int remainingTroops = party.MemberRoster.TotalRegulars;
            if (remainingTroops != 0)
                throw new InvalidOperationException(
                    "The guest party still contains " + remainingTroops +
                    " generated non-hero troops after cleanup."
                );

            HostConsole.WriteLine(
                "[*] Cleared " + generatedTroops +
                " default troops from the joining player's party; Hero/companions were preserved."
            );
        }

        public static void ApplyHumanControl(MobileParty party)
        {
            if (party == null || !party.IsActive)
                return;

            // Real campaign parties are rendered by Bannerlord's normal map-party system.
            party.IsVisible = true;
            if (party.Party != null)
                party.Party.SetVisualAsDirty();

            if (party.Ai == null)
                return;

            party.Ai.SetDoNotMakeNewDecisions(true);
            party.Ai.SetInitiative(0f, 0f, 8760f);

            // Match NativeCoop's join behavior: keep the newly joined party stationary
            // until the owning player issues an authoritative movement order.
            if (party.MapEvent == null && party.CurrentSettlement == null)
                party.SetMoveModeHold();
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
            try
            {
                MobileParty hostParty = MobileParty.MainParty;
                if (hostParty != null && hostParty.CurrentSettlement != null)
                    return hostParty.CurrentSettlement;

                bool hasOrigin = hostParty != null;
                Vec2 origin = hasOrigin
                    ? hostParty.Position.ToVec2()
                    : new Vec2(0f, 0f);

                Settlement nearestCultureTown = null;
                Settlement nearestTown = null;
                Settlement fallback = null;
                float nearestCultureDistance = float.MaxValue;
                float nearestDistance = float.MaxValue;

                foreach (Settlement settlement in Settlement.All)
                {
                    if (settlement == null || !settlement.IsTown)
                        continue;

                    if (fallback == null)
                        fallback = settlement;

                    Vec2 candidate = settlement.Position.ToVec2();
                    Vec2 delta = candidate - origin;
                    float distance = hasOrigin ? delta.LengthSquared : 0f;

                    if (distance < nearestDistance)
                    {
                        nearestDistance = distance;
                        nearestTown = settlement;
                    }

                    if (settlement.Culture == culture &&
                        distance < nearestCultureDistance)
                    {
                        nearestCultureDistance = distance;
                        nearestCultureTown = settlement;
                    }

                    if (!hasOrigin && settlement.Culture == culture)
                        return settlement;
                }

                return nearestCultureTown ?? nearestTown ?? fallback;
            }
            catch
            {
                foreach (Settlement settlement in Settlement.All)
                {
                    if (settlement != null && settlement.IsTown &&
                        settlement.Culture == culture)
                        return settlement;
                }

                foreach (Settlement settlement in Settlement.All)
                {
                    if (settlement != null && settlement.IsTown)
                        return settlement;
                }

                return null;
            }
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

        private static readonly MethodInfo BearingSetter =
            AccessTools.PropertySetter(typeof(MobileParty), "Bearing");

        private static float _snapshotInterval = 0.25f;

        public static void Place(
            MobileParty party,
            float x,
            float y,
            bool onLand)
        {
            Place(party, x, y, onLand, 0f, 0f, false);
        }

        public static void Place(
            MobileParty party,
            float x,
            float y,
            bool onLand,
            float bearingX,
            float bearingY)
        {
            Place(party, x, y, onLand, bearingX, bearingY, true);
        }

        private static void Place(
            MobileParty party,
            float x,
            float y,
            bool onLand,
            float bearingX,
            float bearingY,
            bool updateBearing)
        {
            if (party == null || !party.IsActive ||
                float.IsNaN(x) || float.IsInfinity(x) ||
                float.IsNaN(y) || float.IsInfinity(y))
                return;

            if (updateBearing &&
                BearingSetter != null &&
                !float.IsNaN(bearingX) && !float.IsInfinity(bearingX) &&
                !float.IsNaN(bearingY) && !float.IsInfinity(bearingY))
            {
                try
                {
                    Vec2 bearing = new Vec2(bearingX, bearingY);
                    if (bearing.LengthSquared > 0.0001f)
                        BearingSetter.Invoke(party, new object[] { bearing });
                }
                catch
                {
                }
            }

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
                if (party.Party != null)
                    party.Party.SetVisualAsDirty();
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
                    if (party.Party != null)
                        party.Party.SetVisualAsDirty();
                    track.Gliding = false;
                    Gliding.RemoveAt(i);
                }
                else
                {
                    party.Position = new CampaignVec2(
                        position + delta.Normalized() * step,
                        track.OnLand
                    );
                    if (party.Party != null)
                        party.Party.SetVisualAsDirty();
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

            if (party == null || !party.IsActive)
                return;

            // Force visibility only for the two human-controlled parties.
            if (string.Equals(party.StringId, MpcSession.HostPartyId, StringComparison.Ordinal) ||
                string.Equals(party.StringId, MpcSession.RemoteHostPartyId, StringComparison.Ordinal))
                party.IsVisible = true;

            MpcClientMapMotion.Place(
                party,
                state.X,
                state.Y,
                true,
                state.BearingX,
                state.BearingY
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

        /*
         * Host-side application for the one authenticated remote human
         * party. It deliberately does not create missing parties or
         * apply the guest-supplied position: movement remains host-owned.
         */
        public static bool ApplyAuthorizedGuestRoster(
            MpcPartyRosterData data,
            RemoteCampaignPlayerRecord record)
        {
            if (Campaign.Current == null || data == null || record == null)
                return false;

            if (!string.Equals(data.PartyId, record.PartyId, StringComparison.Ordinal) ||
                !string.Equals(data.OwnerId, record.HeroId, StringComparison.Ordinal))
                return false;

            MobileParty party = FindParty(record.PartyId);
            Hero hero = Hero.Find(record.HeroId);

            if (party == null || hero == null ||
                party.LeaderHero != hero ||
                hero.PartyBelongedTo != party ||
                party.MapEvent != null)
                return false;

            SyncTroops(party.MemberRoster, data.Troops);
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


namespace MultiplayerCampaignRebuildLayer
{
    internal static class MpcClientWorldRelationsMirror
    {
        private static readonly ConcurrentQueue<MpcWorldRelationsData> Pending =
            new ConcurrentQueue<MpcWorldRelationsData>();

        private static MpcWorldRelationsData _latest;
        private static long _lastRevision;

        public static void Enqueue(byte[] payload)
        {
            MpcWorldRelationsData state;
            if (MpcWorldRelationsCodec.TryDecode(payload, out state) && state != null)
                Pending.Enqueue(state);
        }

        public static void Flush()
        {
            if (Campaign.Current == null)
                return;

            while (Pending.TryDequeue(out MpcWorldRelationsData next))
            {
                if (next != null && next.Revision >= _lastRevision)
                {
                    _latest = next;
                    _lastRevision = next.Revision;
                }
            }

            if (_latest == null)
                return;

            Apply(_latest);
        }

        private static void Apply(MpcWorldRelationsData state)
        {
            if (state == null || Campaign.Current == null)
                return;

            HashSet<string> fighting = new HashSet<string>(
                state.Fighting,
                StringComparer.Ordinal
            );

            ApplySieges(state.Sieges);
            ApplyArmies(state.Armies, state.Attached);
            ApplySettlementPresence(state.Inside);

            /*
             * Battles are deliberately not created here. Bannerlord's
             * MapEvent and mission setup require the separate battle
             * replication path. Keep the host's fighting IDs so local
             * cleanup never finalizes the guest's own battle by mistake.
             */
        }

        private static bool IsGuestMainParty(MobileParty party)
        {
            return party != null && party == MobileParty.MainParty;
        }

        private static bool IsGuestBesieger(Settlement settlement)
        {
            MobileParty main = MobileParty.MainParty;
            return main != null &&
                (main.CurrentSettlement == settlement ||
                 main.BesiegedSettlement == settlement);
        }

        private static MobileParty FindParty(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;

            foreach (MobileParty party in MobileParty.All)
            {
                if (party != null &&
                    string.Equals(party.StringId, id, StringComparison.Ordinal))
                    return party;
            }

            return null;
        }

        private static Dictionary<string, MpcPartyGroupData> IndexGroups(
            List<MpcPartyGroupData> groups)
        {
            Dictionary<string, MpcPartyGroupData> result =
                new Dictionary<string, MpcPartyGroupData>(StringComparer.Ordinal);

            if (groups == null)
                return result;

            for (int i = 0; i < groups.Count; i++)
            {
                MpcPartyGroupData group = groups[i];
                if (group != null && !string.IsNullOrWhiteSpace(group.Key))
                    result[group.Key] = group;
            }

            return result;
        }

        private static void ApplySieges(List<MpcPartyGroupData> desiredSieges)
        {
            Dictionary<string, MpcPartyGroupData> desired =
                IndexGroups(desiredSieges);

            foreach (Settlement settlement in Settlement.All)
            {
                if (settlement == null || IsGuestBesieger(settlement))
                    continue;

                SiegeEvent currentSiege = settlement.SiegeEvent;
                MpcPartyGroupData group;
                bool shouldHaveSiege =
                    desired.TryGetValue(settlement.StringId, out group);

                if (currentSiege != null && !shouldHaveSiege)
                {
                    try
                    {
                        List<MobileParty> affected = new List<MobileParty>();
                        foreach (MobileParty party in MobileParty.All)
                        {
                            if (party != null &&
                                party.BesiegedSettlement == settlement)
                                affected.Add(party);
                        }

                        currentSiege.FinalizeSiegeEvent();

                        for (int i = 0; i < affected.Count; i++)
                        {
                            MobileParty party = affected[i];
                            if (party != null && party.IsActive)
                            {
                                party.BesiegerCamp = null;
                                Redraw(party);
                            }
                        }

                        if (settlement.Party != null)
                            settlement.Party.SetVisualAsDirty();
                    }
                    catch (Exception ex)
                    {
                        HostConsole.WriteLine("[!] Could not end mirrored siege at " +
                            settlement.StringId + ": " + ex.Message);
                    }

                    continue;
                }

                if (!shouldHaveSiege || group == null ||
                    group.Parties.Count == 0)
                    continue;

                List<MobileParty> besiegers = new List<MobileParty>();
                for (int i = 0; i < group.Parties.Count; i++)
                {
                    MobileParty party = FindParty(group.Parties[i]);
                    if (party != null && party.IsActive &&
                        !IsGuestMainParty(party))
                        besiegers.Add(party);
                }

                if (besiegers.Count == 0)
                    continue;

                try
                {
                    if (settlement.SiegeEvent == null)
                    {
                        MobileParty leader = besiegers[0];
                        if (leader.BesiegerCamp != null)
                            leader.BesiegerCamp = null;

                        Campaign.Current.SiegeEventManager.StartSiegeEvent(
                            settlement,
                            leader
                        );

                        Redraw(leader);
                        if (settlement.Party != null)
                            settlement.Party.SetVisualAsDirty();
                    }

                    SiegeEvent activeSiege = settlement.SiegeEvent;
                    if (activeSiege == null)
                        continue;

                    for (int i = 0; i < besiegers.Count; i++)
                    {
                        MobileParty party = besiegers[i];
                        if (party.BesiegedSettlement != settlement)
                        {
                            party.BesiegerCamp = activeSiege.BesiegerCamp;
                            Redraw(party);
                        }
                    }

                    HashSet<string> keep =
                        new HashSet<string>(group.Parties, StringComparer.Ordinal);

                    foreach (MobileParty party in MobileParty.All)
                    {
                        if (party == null || party.BesiegedSettlement != settlement ||
                            keep.Contains(party.StringId))
                            continue;

                        party.BesiegerCamp = null;
                        Redraw(party);
                    }
                }
                catch (Exception ex)
                {
                    HostConsole.WriteLine("[!] Could not apply mirrored siege at " +
                        settlement.StringId + ": " + ex.Message);
                }
            }
        }

        private static void ApplyArmies(
            List<MpcPartyGroupData> desiredArmies,
            List<MpcPartyGroupData> desiredAttached)
        {
            Dictionary<string, MpcPartyGroupData> armies =
                IndexGroups(desiredArmies);
            Dictionary<string, MpcPartyGroupData> attached =
                IndexGroups(desiredAttached);

            MobileParty guestMainParty = MobileParty.MainParty;

            HashSet<Army> existingArmies = new HashSet<Army>();
            foreach (MobileParty party in MobileParty.All)
            {
                if (party != null && party.Army != null)
                    existingArmies.Add(party.Army);
            }

            foreach (Army army in existingArmies)
            {
                if (army == null || army == (guestMainParty != null ? guestMainParty.Army : null))
                    continue;

                MobileParty leader = army.LeaderParty;
                if (leader == null || !armies.ContainsKey(leader.StringId))
                {
                    try
                    {
                        List<MobileParty> members = new List<MobileParty>();
                        foreach (MobileParty party in army.Parties)
                            if (party != null)
                                members.Add(party);

                        DisbandArmyAction.ApplyByUnknownReason(army);

                        for (int i = 0; i < members.Count; i++)
                            Redraw(members[i]);
                    }
                    catch (Exception ex)
                    {
                        HostConsole.WriteLine("[!] Could not disband stale mirrored army: " +
                            ex.Message);
                    }
                }
            }

            foreach (KeyValuePair<string, MpcPartyGroupData> item in armies)
            {
                MobileParty leader = FindParty(item.Key);
                if (leader == null || !leader.IsActive ||
                    IsGuestMainParty(leader))
                    continue;

                Army army = leader.Army;

                /*
                 * If this party already follows another army, do not
                 * accidentally create a second army around it. The
                 * host's snapshot will first move it out of that army.
                 */
                if (army != null && army.LeaderParty != leader)
                    continue;

                if (army == null)
                {
                    Kingdom kingdom = leader.ActualClan != null
                        ? leader.ActualClan.Kingdom
                        : null;

                    if (kingdom == null)
                        continue;

                    try
                    {
                        ConstructorInfo armyConstructor = null;
                        foreach (ConstructorInfo candidate in
                            typeof(Army).GetConstructors(
                                BindingFlags.Instance |
                                BindingFlags.Public |
                                BindingFlags.NonPublic))
                        {
                            ParameterInfo[] parameters = candidate.GetParameters();
                            if (parameters.Length == 3 &&
                                parameters[0].ParameterType == typeof(Kingdom) &&
                                parameters[1].ParameterType == typeof(MobileParty) &&
                                parameters[2].ParameterType.IsEnum)
                            {
                                armyConstructor = candidate;
                                break;
                            }
                        }

                        if (armyConstructor == null)
                            continue;

                        ParameterInfo[] armyParameters =
                            armyConstructor.GetParameters();

                        object armyType = Enum.ToObject(
                            armyParameters[2].ParameterType,
                            0
                        );

                        army = armyConstructor.Invoke(
                            new object[] { kingdom, leader, armyType }
                        ) as Army;

                        if (army == null || army.LeaderParty != leader)
                            continue;
                    }
                    catch
                    {
                        continue;
                    }
                }

                MpcPartyGroupData attachedGroup;
                HashSet<string> attachedIds = new HashSet<string>(
                    attached.TryGetValue(item.Key, out attachedGroup)
                        ? attachedGroup.Parties
                        : new List<string>(),
                    StringComparer.Ordinal
                );

                for (int i = 0; i < item.Value.Parties.Count; i++)
                {
                    MobileParty member = FindParty(item.Value.Parties[i]);
                    if (member == null || !member.IsActive ||
                        IsGuestMainParty(member) ||
                        member == leader)
                        continue;

                    try
                    {
                        if (member.Army != army)
                            member.Army = army;

                        MobileParty desiredAttachment =
                            attachedIds.Contains(member.StringId) ? leader : null;

                        if (member.AttachedTo != desiredAttachment)
                            member.AttachedTo = desiredAttachment;

                        Redraw(member);
                    }
                    catch (Exception ex)
                    {
                        HostConsole.WriteLine("[!] Could not mirror army member " +
                            member.StringId + ": " + ex.Message);
                    }
                }

                Redraw(leader);
            }
        }

        private static void ApplySettlementPresence(
            List<MpcPartyGroupData> desiredInside)
        {
            Dictionary<string, string> desired =
                new Dictionary<string, string>(StringComparer.Ordinal);

            if (desiredInside != null)
            {
                for (int i = 0; i < desiredInside.Count; i++)
                {
                    MpcPartyGroupData group = desiredInside[i];
                    if (group == null)
                        continue;

                    for (int j = 0; j < group.Parties.Count; j++)
                        desired[group.Parties[j]] = group.Key;
                }
            }

            foreach (MobileParty party in MobileParty.All)
            {
                if (party == null || !party.IsActive ||
                    IsGuestMainParty(party) ||
                    party.IsGarrison || party.IsMilitia ||
                    party.MapEvent != null)
                    continue;

                string settlementId;
                Settlement target = null;

                if (desired.TryGetValue(party.StringId, out settlementId))
                {
                    foreach (Settlement settlement in Settlement.All)
                    {
                        if (settlement != null &&
                            string.Equals(
                                settlement.StringId,
                                settlementId,
                                StringComparison.Ordinal))
                        {
                            target = settlement;
                            break;
                        }
                    }
                }

                if (party.CurrentSettlement == target)
                    continue;

                try
                {
                    party.CurrentSettlement = target;
                    Redraw(party);
                }
                catch (Exception ex)
                {
                    HostConsole.WriteLine("[!] Could not mirror settlement presence for " +
                        party.StringId + ": " + ex.Message);
                }
            }
        }

        private static void Redraw(MobileParty party)
        {
            if (party == null)
                return;

            try
            {
                if (party.Party != null)
                    party.Party.SetVisualAsDirty();
            }
            catch
            {
            }
        }

        public static void Clear()
        {
            while (Pending.TryDequeue(out _))
            {
            }

            _latest = null;
            _lastRevision = 0;
        }
    }
}
