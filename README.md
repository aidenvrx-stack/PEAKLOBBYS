# PEAK LOBBYS V2
Lobby browser with Vanilla and Modded tabs. F6 opens it.

## Build
`dotnet build -c Release` (add `-p:GameDir="D:\...\PEAK"` if needed), then copy
`bin/Release/netstandard2.1/PeakLobbysV2.dll` to `PEAK\BepInEx\plugins`.

## Cheat blocking
- You can't join or host from this browser while a blocked mod is loaded.
- As host, players whose copy of this mod reports a blocked or missing mod are removed.
- It matches plugin names, so a renamed or modified cheat can get past it.

## How to join (main menu only)
1. Press F6 and open Vanilla or Modded.
2. Press Refresh, then Join. Modded lobbies need the listed mods.

## How to host
1. Start a game as host.
2. Press F6 and open My Lobby.
3. Choose Public, Friends or Invite only, then press Create / Apply.

Everyone needs this mod to see the lobby list.

## Chat
Press / in a lobby, type and press Enter. Messages show at the top right for 20 seconds and are read aloud (Windows). Turn speech off in the Style tab. Only players with this mod see the chat.




-from The peak trio: This is open sourced for anyone to make there own OR make there own project -Peaker
