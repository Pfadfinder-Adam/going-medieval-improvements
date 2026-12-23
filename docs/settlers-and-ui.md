# Settlers and interface

Each part has its own switch in the config. The numbers are one player's taste and are easy to change.

## Settlers

**Prayer** (`PrayThreshold.cs`). A settler may start to pray at any faith, so he goes to the shrine about 10 times a day for 1 or 2 points. Now a prayer starts only at faith 50 or below, like food starts only when hungry. Forced orders and running prayers are not touched.

**Game hour** (`HourLength.cs`). The game has 52 minutes in an hour (`DateTimeSettings.json`). The plugin sets 60. One game minute is one second, so a day at x1 takes 24 minutes instead of 20.8. The clock of an old save shifts once when it is loaded. Note for modders: a Harmony patch on the generic settings loader crashed Mono at the start, a patch on `RepositoryManager` works.

**Armour only in draft** (`BattleKit.cs`). Armour and helmet stay in their slots, but the speed penalty and the look apply only while drafted. The armour value still counts at all times. A cap can be worn under the helmet: the cap is shown in normal life, the helmet in draft, and both keep the settler warm. `CapRow.cs` adds a row for the cap to the equipment list.

**Clothing warmth by material** (`MaterialWarmth.cs`). In the game a bear fur coat is as warm as the same coat made of linen. Now each material has a factor, for example bear 1.5, wool 1.2, linen 0.7. Light material is better in summer. The factors are estimates, not real data. `MaterialSort.cs` shows the materials in the workshop list from warm to cold.

**Pets.** After each haul a pet may refuse to haul for a time (`AnimalBase.json`: a dog with 80% chance, a cow always). `GM Pet Rest` sets 25% and half an hour. The haul checkbox is now also on the card of the selected pet (`PetHaulCheckbox.cs`), not only in the animal overview.

## Interface

**Backstory, background and pseudonym window** (`Traits.cs`). The effects of an entry are only in the tooltip, so a player has to point at 60 entries one by one. Now each card shows name, cost, skills and job preferences. The window is bigger and has two columns. With `GM Shared Traits` both lists can be used in both slots, and the same entry cannot be picked twice.

**Groups** (`GmTweaks.cs`, `Ui.cs`). Ctrl + digit saves a group, Shift + digit selects it, a second press moves the camera to it. A small bar at the top shows the groups and an All button.

**Settler cards.** The cards in the left bar can be dragged into another order.

**Speed x8.** One more step after x4 (press 3 again).

**Scenario editor.** The limit of 10 settlers is only in the editor field. The plugin raises it to 50. The start with 20 settlers works. The character screens need a scroll area then, which the plugin adds.

**Large maps** (`GmTweaks.cs`, `GM Map Sizes`). The map arrays are sized once at the start for 266 x 16 x 266, before mods are loaded, so a mod with a larger map would run past them. The plugin reserves more first. The 317 x 317 map is not yet played.
