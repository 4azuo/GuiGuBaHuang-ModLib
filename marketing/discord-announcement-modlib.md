@everyone
# Fouru's ModLib v2.4.8 is out!
The shared library behind my mods. Update it, keep it at the **top of the mod list**, then restart the game.

## For players
- **Support window:** the support pages of a mod side by side (Ko-fi and Patreon)
- **Languages:** mods can add their own languages to the language selector of the title screen
- **Websites:** a new title-screen button (under "Powered by ModLib") lists the websites of the mods. First, the Fouru website: link your account once for every mod (you allow a code in your browser, no password in the game)
- **Widescreen:** mod windows keep their layout on 16:10 and 21:9
- **Fixed:** units at full experience get their breakthrough back

## For modders (since 2.4.5)
- `WebsiteHelper.Register`: your website in the Websites window (a link or your own page)
- `DungeonHelper.IsSpar` **fixed**; `KillCounts(dead)`: no kill in a spar, the arena or the Trail of Lightning
- `WUnitHelper.SyncBottleneck` + built-in `ModUnitEvent`
- `SpecialNpcHelper` (2.4.7): NPCs your random events should leave alone (Five Blooms heroines, named NPCs)
- Languages (2.4.8): `ModConf/languages.json` (`[{ "code": "ko", "name": "한국어" }]`) + `ModConf/ko/*_localText.json` adds a language to the selector (`LanguageHelper`)
- Support pages (2.4.8): `SUPPORT_URLS` / `SUPPORT_IMAGES` (static string arrays of your ModMain), shown side by side
- UI grids stay in the 16:9 box (`UIHelper.GetUIBoxWidth / Height`)

## Links
- **Steam:** <https://steamcommunity.com/sharedfiles/filedetails/?id=3385996759>
- **Source, docs, how to create a mod:** <https://github.com/4azuo/GuiGuBaHuang-ModLib/>
- **Example mod:** <https://github.com/4azuo/GuiGuBaHuang-Taoist/>

Questions and bugs: **#modlib-discussion** and **#modlib-bug-reports**.
Free and open source (MIT). A 👍 on the Workshop helps a lot, or a coffee on [Ko-fi](<https://ko-fi.com/fouru>) · [Patreon](<https://www.patreon.com/Fouru>). **Building a mod with it? Show us!** 👇
