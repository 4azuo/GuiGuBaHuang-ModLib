@everyone
# Fouru's ModLib v2.3.12 is out!
The shared library behind my mods. Update it, keep it at the **top of the mod list**, then restart the game.

## For players
- **Fixed: text boxes:** you can type in the text boxes of the mod windows again (the game moved the focus to the OK button, e.g. the destiny filters of Taoist)

## For modders (since 2.3.10)
- `ProfileHelper`: time sections of code while it measures, nested sections, the game's work apart; ModLib times its dispatch of the game events and every handler of your mod (`<CacheId>.OnBattleUnitHit`...), off it costs one bool read
- `BattleHelper.UnitsThisFrame()` / `UnitsChanged()`: the units of a battle read once a frame
- `VectorHelper.CalRange` **fixed:** the distance of two grid cells is now `max(|dx|, |dy|)` (it was the shorter axis: a cell far away on the same row was 0), plus `CalRange(ax, ay, bx, by)`
- Autotest: `AnswerDramas(labels)` answers a drama your mod opens by itself, the log is saved every second, the open UIs are logged when the game hangs

## Links
- **Steam:** <https://steamcommunity.com/sharedfiles/filedetails/?id=3385996759>
- **Source, docs, how to create a mod:** <https://github.com/4azuo/GuiGuBaHuang-ModLib/>
- **Example mod:** <https://github.com/4azuo/GuiGuBaHuang-Taoist/>

Questions and bugs: **#modlib-discussion** and **#modlib-bug-reports**.
Free and open source (MIT). A 👍 on the Workshop helps a lot, or a coffee on [Ko-fi](<https://ko-fi.com/fouru>) · [Patreon](<https://www.patreon.com/cw/Fouru>). **Building a mod with it? Show us!** 👇
