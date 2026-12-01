@everyone
# Fouru's ModLib v2.3.10 is out!
The shared library behind my mods. **Taoist 6.4.1 needs this version**: update it, keep it at the **top of the mod list**, then restart the game.

## For players
- **Faster months:** the monthly tick of the mods is much lighter in big worlds, and time skips are spread over frames
- **Dramas take turns:** one story drama at a time, and a battle waits (no sudden end) while you read its dramas
- **Ultrawide:** text dialog grids stay within the parchment (fixed and tested by **arcaneink**, thank you!)
- **Support window:** one Support button in the bottom-right corner of the title screen
- **Fixed:** a crash when the game closed a mod window first

## For modders (since 2.3.00)
- Drama queue + battle hold: your battle dramas are read before the battle can end
- `UIPanelHelper`: drawing kit for information windows
- `SupportHelper`: `SUPPORT_URL` / `SUPPORT_QR` / `SUPPORT_NAME` on your entry class, shown in the Support window
- `LicenseHelper`: supporter-key mods, checked offline
- `BalanceStatsHelper`: balance numbers of a play, saved per mod
- `EffectStage`, help buttons, options saving only changed values, private mods (no Workshop upload)
- Autotest: video clips of a scenario, runner waits for an idle game, games closed with their run

## Links
- **Steam:** <https://steamcommunity.com/sharedfiles/filedetails/?id=3385996759>
- **Source, docs, how to create a mod:** <https://github.com/4azuo/GuiGuBaHuang-ModLib/>
- **Example mod:** <https://github.com/4azuo/GuiGuBaHuang-Taoist/>

Questions and bugs: **#modlib-discussion** and **#modlib-bug-reports**.
Free and open source (MIT). A 👍 on the Workshop helps a lot, or a coffee on [Ko-fi](<https://ko-fi.com/fouru>). **Building a mod with it? Show us!** 👇
