# Multiplayer Campaign

## Source of truth

The only maintained C# source is in `rebuild/`. Build the module from:

```powershell
dotnet restore rebuild/MultiplayerCampaignRebuild.csproj
dotnet build rebuild/MultiplayerCampaignRebuild.csproj --configuration Release --no-restore
```

The resulting DLL is `rebuild/bin/Release/netstandard2.0/MultiplayerCampaign.dll`.

## Installable build

Use the `MultiplayerCampaign-LAN-Player-Identity` artifact produced by the `Validate LAN Player Identity` workflow on the `lan-independent-player-heroes` branch. Do not install an old DLL copied from a previous build directory; compiled binaries are deliberately not committed to this source branch.

## Networking

The client has one TCP connection owner: `MpcNetworkReconnectController`. `MultiplayerNetworkClient.Connect/Disconnect` are thin entry points to that owner. The old parallel `ConnectAsync`/cleanup implementation has been removed. The host campaign remains authoritative and is transferred over TCP; local save files are not a substitute for that transfer.
