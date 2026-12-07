<p align="center">
  <img src="icon.png" width="96" alt="Gamepass Catalogue icon">
</p>

<h1 align="center">Gamepass Catalogue (Unofficial) for Playnite</h1>

<p align="center">
  <b>The Xbox Game Pass games in your country and plan, in Playnite: console, PC and cloud, with leaving and coming-soon dates.</b>
</p>

<p align="center">
  <a href="https://github.com/MusaibUmar/GamePassCatalogue_playnite/releases/latest"><img src="https://img.shields.io/github/v/release/MusaibUmar/GamePassCatalogue_playnite?label=Download&style=for-the-badge" alt="Download the latest release"></a>
</p>

<p align="center"><img src="docs/library.png" alt="Playnite library with the plugin's games"></p>

> Unofficial community plugin. Not affiliated with, endorsed by, or sponsored by Microsoft. Xbox and Xbox Game Pass are trademarks of Microsoft Corporation.

## Install in 3 steps

1. Download the `.pext` from the [latest release](https://github.com/MusaibUmar/GamePassCatalogue_playnite/releases/latest) and drag it onto Playnite.
2. In the settings that open, pick your country, your plan and the platforms you play on.
3. Run **Update Game Library → Gamepass Catalogue (Unofficial)**.

## Features

- **85 countries.** The settings only offer what your country sells: some sell only PC Game Pass, and cloud play exists in fewer countries. Anything not offered is greyed out with the reason.
- **Your plan only:** Essential, Premium, Ultimate or PC Game Pass, with day-one releases, EA Play and Ubisoft+ Classics where the plan includes them
- **Platforms:** Xbox console, PC and Xbox Cloud Gaming
- **Leaving and coming soon:** a warning before a game leaves, its last day as a tag, and games announced but not yet out (optional)
- **Filters:** players (single, local, online, any mix), age rating, star rating, release years, genres, content warnings, and "Optimized for Xbox Series X|S"
- **Full metadata:** cover, background, description, genres, developers, publishers, release date, rating, age rating and features
- **Tags:** the list each game is on, "Leaving soon (last day …)", "Coming soon (arrives …)" and "New this <month>"
- **Play button:** open the game in the Xbox app, stream it in your browser (xbox.com/play, where cloud is offered), or ask each time
- **No login:** reads a free public catalogue API, and keeps the last copy for when it's offline

<p align="center">
  <img src="docs/details.png" width="260" alt="Game details page">
  &nbsp;
  <img src="docs/settings.png" width="560" alt="Settings: country, plan and platforms">
</p>

## Updating

- **Catalogue:** updates by itself, checked once a day by default (1–168 hours under **Advanced**).
- **Plugin:** the plugin checks GitHub once a day and shows a Playnite notification when a new version is out. Download the `.pext` and drag it onto Playnite; your settings are kept. You can turn the check off in the settings.

## Privacy and safety

- **What the plugin sends:** a request to `brainlesswarrior.lunaplaynite.workers.dev` for your country's list, at most once per check interval. No account, login or personal data.
- **Update check:** once a day, a request to `api.github.com` for this repository's latest release.
- **Untrusted data:** store links must be `https` on `www.xbox.com`, images on `store-images.s-microsoft.com`, and play links are built only from validated Xbox product IDs.

## Limitations

- The plugin can't see whether you're subscribed or what you've installed; it lists what the plan offers.
- Without a subscription, Play opens the game's page in the Xbox app, where it offers to subscribe.

## Building

```
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This compiles with `csc` against `Playnite.SDK.dll` from `%LOCALAPPDATA%\Playnite` and writes the `.pext` to `dist\`.

## Changing your choices later

- **Settings:** Add-ons → Extensions settings → Libraries → the plugin. After saving, run **Update Game Library** for it.
- **Hiding a single game for good:** remove it from Playnite and tick *Exclude from future imports*.
