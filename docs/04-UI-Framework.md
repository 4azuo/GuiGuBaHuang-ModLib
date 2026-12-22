# ModLib - UI framework

`ModLib.Object.UI*` builds custom UI on top of the game's uGUI by **copying sample components** (from `UISample`, loaded at `OnInitMod`) and placing them on a grid.

## Containers

| Class | Base game UI | Use |
|---|---|---|
| `UICover<T>` | the UI you cover (`T : UIBase`) | Add items on top of an existing game UI (grid = whole screen). Create it in `OnOpenUIEnd` for that UI |
| `UICoverTextInfoLong` | an opened `UITextInfoLong` | `UICover` with the grid of `UICustom1` (the dialog area): items land where they would in a `UICustom1` window. Used by the exception dialog for its red note at the bottom |
| `UICustom1` | `UITextInfoLong` | Big custom window (title, OK button, optional Cancel) |
| `UICustom2` | `UITextInfo` | Small custom window |

All containers derive from `UICustomBase` and register themselves in `UIHelper.UIs` (`UIHelper.GetUICustomBase(UIType.X)` returns the custom UIs of a game UI).

**One window of a type at a time**: `UICustom1` / `UICustom2` are the game's `UITextInfoLong` / `UITextInfo`, and the game keeps one of each. A `new UICustom1(...)` while another `UITextInfoLong` is open (a notice of a mod on the title screen...) writes its items over that window. Open them with `UICustom1.WhenFree(() => { var ui = new UICustom1(...); ...fill... })` (`UICustom2.WhenFree` likewise): opened now when the UI is free, else queued (`UICustomQueue`) and opened once the window before it is closed, one at a time, in order (`ModMaster.OnMonoUpdate`). Code that needs the window goes inside the lambda; a test waits for it. A game window opened directly (`g.ui.OpenUISafe<UITextInfoLong>(...).InitData(...)`, a notice of the title screen) goes through `WhenFree` too: it bypasses the queue otherwise and is drawn over the window open. ModLib's own dialogs (`ModMaster.ShowException` / `ShowKnownError`, the screen ratio warning, the error reports consent) wait the same way.

**Chosen item**: `UIGlowHelper.Add(ui, w, h)` adds a pulsing gold frame (hidden; add it after the items it frames), `UIGlowHelper.Place(glow, button, show)` puts it around the chosen button (a tab, a row, an icon). It pulses while the window updates (`IsAutoUpdate`).

Grid: `Columns`/`Rows` are coordinates built from the bounds and `UIHelper.GetUIDeltaX/Y()`; use `FirstCol/MidCol/LastCol`, `FirstRow/MidRow/LastRow`. Every `AddXxx` has an absolute `(float x, float y)` and a grid `(int col, int row)` overload.

## Items

An input keeps its focus (`UIInputFocusGuard`, 2.3.11): the game selects the OK button of its window (`UITextInfoLong`'s `G:btnOK`) as soon as an input is selected, so the caret showed for a frame and nothing could be typed. `EventSystem.SetSelectedGameObject` is patched once (the first `AddInput`): while an input of a mod is selected, a new selection is refused unless the player clicks on that object (the mouse pressed over it); clearing the selection stays allowed. Every `UIItemInput` registers itself (`Dispose` unregisters it), nothing to do in a mod. While the player types in such an input (selected, with the caret), the keys the game reads answer "not pressed" (2.4.17: `UnityEngine.Input.GetKey` / `GetKeyDown` / `GetKeyUp` of a `KeyCode` and `InputSDK.GetKey` / `GetKeyDown` / `GetKeyUp` of an `InputButton` patched, `UIInputFocusGuard.Typing` read once a frame): the letters typed no longer open the bag, the character window or move the player. Since 2.4.17 an input calls the `ChangeAct` of its `UIItemWork` at every change of its text (typed, pasted or `Set`), with the new text, as a slider or a toggle does; before, it was never called (read `Get()`).

`AddText`, `AddButton(…, Action act, string text)`, `AddToggle`, `AddSlider`, `AddInput`, `AddSelect` (dropdown: a toggle shows the value, its options open in a `UIPopupMenu` right under it, 2.4.9: `SelectedIndex`, `Selections`, `SetSelections`, `SelectIndex`, `IsShownList`, `OptionMenu`; the look of the game's dropdowns by default, `SetStyle(UIItemSelect.SelectStyle.ModLib)` for the dark one of ModLib, `UIItemSelect.DefaultStyle` for every dropdown that does not choose, `CustomStyle` for its own `MenuStyle`), `AddImage`, and composites `AddCompositeSlider/Toggle/Select/Input` ("prefix + component + postfix"). Each item is fluent:

```csharp
var ui = new UICover<UIFateFeature>(e.ui);
ui.AddButton(ui.MidCol, ui.MidRow + 4, OnClick, GameTool.LS("mytext001"))
  .Size(200f, 40f)
  .Format(Color.black, 16)
  .Align(TextAnchor.MiddleCenter)
  .SetWork(new UIItemWork
  {
      Formatter = ActionHelper.WTracedFunc<UIItemBase, object[]>(x => new object[] { g.world.playerUnit.GetUnitMoney() }),
      UpdateAct = ActionHelper.WTracedAction<UIItemBase>(x => x.Active(!g.world.playerUnit.IsFullExp())),
  });
ui.IsAutoUpdate = true;   // refreshed every 100 ms by ModUIEvent
```

* `UIItemWork`: `Formatter` (format args of the text), `ChangeAct` (value changed), `UpdateAct`, `EnableAct`, `ActiveAct`.
* `Pos(...)` overloads place an item relative to another object (`Pos(gameObject, dx, dy)`); `SetParentTransform` re-parents it.
* Paging: `AddPage()` / `AddPage(loader)` then add items; `IsShowNavigationButtons = true` shows prev/next; `Pages[i].Active()`.
* Wrap callbacks with `ActionHelper.TracedAction/TracedUnityAction/TracedIl2Action` so exceptions are logged instead of crashing the game.

## Helpers

`g.ui.OpenUISafe<T>(UIType.X)`, `g.ui.HasUI(UIType.X)`, `ui.IsExists()`, `g.ui.MsgBox(title, text, MsgBoxButtonEnum.YesNo, onYes)`, `UIHelper.UpdateAllUI()`. Existing game components can be cloned with `Copy()` / replaced with `Replace()` (see `CompHelper`).

## Scrolling area (2.4.0)

`ui.AddScroll(x, y, w, h, backColor)` returns a `UIItemScroll`: a frame (an image of the sample, its color the
background) that clips its content (`RectMask2D`) and scrolls it up and down (`ScrollRect`: the mouse wheel over it, a
drag; a thumb at its right edge shows where the view is). Items made by the UI as usual (`AddButton`, `AddText`,
`AddImage`...) are put in it:

```csharp
var list = ui.AddScroll(x, y, 600f, 400f, new Color(0.96f, 0.91f, 0.80f, 0.92f));
for (var i = 0; i < names.Count; i++)
    list.AttachRow(ui.AddButton(0f, 0f, () => Pick(i), names[i]).Size(200f, 28f), -150f, i, 30f); // x from the middle, row i
list.ScrollToTop();
```

* `Attach(item, x, yFromTop)`: x from the middle of the frame, y down from the top of the content; `AttachRow(item, x,
  row, rowHeight)` also grows `ContentHeight` (how far it scrolls); `Move(item, x, yFromTop)` moves an item already in it
  (a list filtered again: hide the others with `Active(false)`, move the shown ones, set `ContentHeight`).
* `ScrollToTop()`, `ScrolledShare` (0 top .. 1 bottom), `Scroll` (the `ScrollRect`), `Content`, `Thumb`, `THUMB_W` (keep
  that strip of the frame free on the right).
* `OnNearEnd`: an endless list - called when the view comes within half a frame of the bottom (or the content does not
  fill the frame; `CheckNearEnd()` checks it now), once per height of the content: add the next items there and grow
  `ContentHeight` (the view stays where it is). Used by `AchievementWindow` (20 cards at a time).
* Used by Taoist's destiny picker (every destiny in one list, no pages).

## Windows of another shape than 16:9 (2.4.5)

The panels of the game keep a 16:9 box in the middle of the canvas (on 16:10 the canvas is higher, on 21:9 wider).
`UIHelper.GetUIBoxWidth()` / `GetUIBoxHeight()` give that box; the grids of `UICover` (the whole box) and of
`UICustom1` / `UICustom2` / `UICoverTextInfoLong` (shares of it), and the steps `GetUIDeltaX()` / `GetUIDeltaY()`, are
measured in it, so an item placed on the grid keeps its place on a panel at any window shape (before 2.4.5 the grids
followed the canvas: their rows spread out on 16:10, their columns on 21:9). The canvas itself:
`GetUIScreenWidth()` / `GetUIScreenHeight()` (an item at an edge of the screen).

## Popup menu at the mouse (2.4.9)

`UIPopupMenu` is a menu opened where the player clicked (moved inside the screen: left of the point / above it when there
is no room), above every window, in the look of `UISideRail` (dark panel, gold border): an optional title, then a row an
item (an icon, its text, a line under it), the row lit under the mouse, separators, grey disabled items. The chosen item
(`Item.Selected`) is gold with a bar on its left; a list higher than `MAX_HEIGHT_SHARE` of the screen scrolls (the chosen
item in view). A click on an item closes the menu and runs its action; a click outside, a right click or Escape closes it
(`ModMaster.OnMonoUpdate` calls `UIPopupMenu.Update()`); `onClosed` runs whatever closed it. Not a game UI: its own canvas (`SORTING_ORDER` 31000, scaled to a 1080 high screen), one
menu at a time.

```csharp
UIPopupMenu.Show(new[]
{
    new UIPopupMenu.Item("Check genuine mod", () => Check(), UIIconHelper.Get(UIIconHelper.Icon.Ok)) { Hint = "Confirmed" },
    UIPopupMenu.Item.Separator(),
    new UIPopupMenu.Item("Open save data folder", () => OpenFolder(), UIIconHelper.Get(UIIconHelper.Icon.Folder)),
    new UIPopupMenu.Item("Not yet", null) { Enabled = false },
}, "Taoist 6.6.4");             // screenPoint: default the mouse; width: 0 = as wide as the texts
```

Its look is a `UIPopupMenu.MenuStyle` (`style` of `Show` / `ShowBelow`): `MenuStyle.ModLib()` (the default: dark panel,
gold border, light texts) or `MenuStyle.Game(font, fontSize)` (the game's own dropdown: the panel drawn with the sprite of
the list of the language dropdown of the game settings, a copy of its row for each item, `UISampleHelper.SelectListSample`
/ `SelectItemSample`, their structure written in the log at start, "UISample select list"; without them
`MenuStyle.GameFlat`: paper panel, dark border, black texts, the chosen item in the red of the game's titles); or a mod's own (colors, border, outline of the texts, font, sizes).
`ShowBelow(rectTransform, items, title, onClosed, width, style)` opens it right under a component, at least as wide (above it when there
is no room under; closed when the component is hidden: its window closed): the dropdown `UIItemSelect` uses it.
`Current`, `CloseCurrent()`, `Click(index)` / `Texts` (tests), `Place(...)` (pure: where the top left corner goes).
`UIIconHelper.Get(icon)`: small icons drawn by code (`Ok`, `Warning`, `Danger`, `Pending`, `Info`, `Folder`; no file).

## Rail beside a window (2.4.4)

`UISideRail` is a dark panel just left of the parchment of a `UITextInfoLong` (`UICustom1`), in the look of the panels of
the world map and of the battle: a title, a row an entry (its name, a line under it), the chosen row in gold with a bar
on its left, scrolled with the mouse wheel when it is higher than the window. It is a child of the canvas of the window
(it closes with it) and not an item of a page: `Clear()` of the window keeps it.

```csharp
// a row a page of the window: a click shows the page, the row of the page shown chosen (Prev / Next too)
UISideRail.ForPages(ui, GameTool.LS("mymod_pages"), new[] { "General", "Battle", "World" });
// any entries: a click runs the action
var rail = UISideRail.Attach(ui, GameTool.LS("mymod_lines"), 250f);
rail.SetItems(lines.Select(l => new UISideRail.Entry(l.Name, l.State, l.Open ? (Color?)Color.cyan : null)).ToList(), i => Show(i));
rail.Select(0);
```

* `Attach(ui, title, width)`: placed left of the parchment (`FRAME_RATE` of the half width of its 16:9 box), its top
  level with it (`TOP_RATE`), narrower when the room left of the window is short (at least `MIN_WIDTH`); `MaxHeight`.
* `SetItems(entries, onClick)` makes the rows again (the chosen one kept); `Select(i)` chooses one (scrolled into view,
  no action), `Click(i)` as the mouse; `Rows` (`Button`, `Name`, `Sub`), `Selected`, `Names`, `ScrollPosition`,
  `IsAlive`, `Destroy()`. Names: icon tokens dropped and a trailing ":" trimmed (`Plain`), cut with "…" to the width.
* `ForPages(ui, title, names)` listens to `UICustomBase.PageChanged` (2.4.4: raised after a page is shown, with its
  index).
* Used by Taoist: S&M Configs and the trainer (their pages), the Stories window (the storylines met).

## Panel beside a window of the game (2.4.16)

`UISidePanel` is a dark panel of facts as high as the frame of a window of the game, just right (or left) of it, in the
look of `UISideRail`: a title, sections (a gold header and a rule), rows "label   value" (the value right, rich text) and
notes (grey, wrapped); scrolled with the mouse wheel when longer than the frame. For a window whose frame is drawn in a
picture, the frame is given as a part of a host `RectTransform` (shares 0..1 of its rect). A child of the host: it
closes with the window.

```csharp
var host = ui.transform.Find("bg").GetComponent<RectTransform>();
var panel = UISidePanel.Find(host, "MyMod_Panel")
    ?? UISidePanel.Attach(host, GameTool.LS("mymod_title"), new Rect(0.16f, 0.11f, 0.68f, 0.79f), UISidePanel.WIDTH, UISidePanel.Side.Right, "MyMod_Panel");
panel.SetLines(new List<UISidePanel.Line>
{
    UISidePanel.Line.Section(GameTool.LS("mymod_sec")),
    UISidePanel.Line.Row(GameTool.LS("mymod_atk"), "1,234 <color=#8ce680>+56</color>"),
    UISidePanel.Line.Note(GameTool.LS("mymod_note")),
});
panel.Show(tabShown);
```

* `Attach(host, title, frame, width, side, name)`: as wide as asked, narrower when the room beside the frame is short
  (at least `MIN_WIDTH`); `Find(host, name)` the panel already there (to fill it again: a window keeps it while open).
* `SetLines(lines)` (the scroll kept), `SetTitle`, `Show(on)`, `Texts` ("label = value", tests), `Width`, `Height`,
  `IsAlive`, `Destroy()`; colors `PANEL`, `SECTION`, `LABEL`, `VALUE`, `NOTE`, `PLUS`.
* Used by Taoist: the window of the imps (All Imps: the imp in battle).

## Windows of a mod (2.4.0)

* `ModWindows` (an instance a mod, e.g. a static field): `Open1(fill)` / `Open2(fill)` open a `UICustom1` / `UICustom2`;
  a window of this mod open there is replaced at once, the window of another mod or of the game is waited for
  (`WhenFree`); `MineOpen(big)`, `CloseMine(big)`. `Open1(fill, theme)` (2.4.16) opens the big window with a theme.
* `WindowTheme` (2.4.16, from Taoist 6.6.7): a look of a big window, a picture of the game (`Texture/BG/<Picture>`, a
  sprite) in place of its parchment, so a window is told at a glance. `Fit` (the part of the picture laid on the paper:
  px of the picture, left, top, right, bottom; null: all), `Inset` (where that part lies in the paper of the parchment:
  its distance to each edge, negative: outside), `Alpha`, `Base` (the paper under a see-through picture). Ready themes,
  measured on the screen: `Politics` (carved wooden frame), `World` (book of clouds), `Cultivation` (golden frame, misty
  painting), `Family` (ink mountain on the paper of Common), `Trade` (stone frame), `Martial` (golden frame, calligraphy),
  `Common` (torn paper with a red rule); `WindowTheme.All`.
* `WindowThemeHelper.Decorate(theme)`: lays the picture on the big window open now (the first child of `Root/Image`:
  under the title, the buttons and the items) and hides the parchment of the game (its `Image` only); `null` (or a
  picture that cannot be loaded) shows the parchment again; a see-through picture without a `Base` keeps the parchment.
  `ThemeShown`, `LastLayout` (sizes and the images of the window left around the picture) for tests; `PictureOf(theme)`.
  Taoist chooses the theme of a window by the file of the code that opens it (`TaoistWindows.Open1`).
* `DialogKit(windows)`: `Msg(title, text)` (the game's message box for a short text, a text window with the lines wrapped
  for a long one), `Msg(title, text, YesNo, yes)`, `Show(title, text, (label, action)...)`, `ShowLong`; `LastText` /
  `LastUIType` / `LastUI` (tests).
* `SheetKit(dialog)`: a window of facts (`Show(title, subtitle, {atlas, name}, rows, note, buttons...)`: a picture on the
  left, "label  value" rows), `LeftText`, `Portrait(ui, unit, ...)`, `RowHeight`.
* `PanelKit(dialog)`: the colors and drawing shortcuts of UIPanelHelper, `Buttons(ui, y, ...)`, `Help`, `Open(title, fill)`,
  a ready window of ranks (`Ranks`, `OpenRanks`, `FillRanks`).
* `ui.AddRect(x, y, w, h, color)` (a colored rectangle that does not catch the clicks), `ui.AddLine(x1, y1, x2, y2,
  thickness, color)`.
