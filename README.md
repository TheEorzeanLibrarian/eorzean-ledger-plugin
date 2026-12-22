
# Eorzean Ledger

A [Dalamud](https://github.com/goatcorp/Dalamud) plugin for FFXIV and the in-game companion for
[Eorzean Ledger](https://eorzeanledger.com/). Link your character once, and the plugin keeps your
ledger up to date while you play: Mentor runs, mounts, achievements and main scenario progress.

## Features

### Mentor
- Detects when you queue and clear **Duty Roulette: Mentor** specifically, not any duty cleared
  while flagged as a Mentor.
- Records the job you played, times the run, tells **Cleared** from **Disbanded**, and counts the
  player commendations you received.
- Submits each run to the website. Runs that fail to submit are queued and retried.
- Shows your Mentor stats and recent runs.
- Offers a one-time **baseline import** of the Mentor Roulette runs you cleared before installing
  the plugin. It reads the count from your achievement progress, or you enter it by hand.

### Mounts
- Syncs the mounts you own to the website.
- Lists missing and collected mounts with their icons, and lets you search them.
- Opens any mount's page on the website.
- Right-click an owned mount to summon it.

### Achievements
- Syncs your completed achievements when you log in.
- Lets you browse achievements by category, filter missing or completed ones, and search.

### Scenario
- Syncs your main scenario quest progress and shows your latest completed quest.

### Fishing
- Syncs your fish log and spearfish log to the website's Fishing Log: on login, after zone
  changes and shortly after a new log entry.
- Times every cast from the line landing to the bite and, once the fish is landed, sends the fish,
  bait and bite time so the website can show bite times per bait. Escaped fish are not sent. It is
  on while fish sync is on and off when it is off, until you change it in the Fishing tab or Settings.

### Beastmaster
- Syncs the beasts in your Master's Bestiary to your character on the website. The game only loads
  your captures once the Master's Bestiary has been opened, so **Sync now** opens it and syncs as it
  loads; after that, new captures sync on their own.
- Lists every beast with its lore, zone, capture method and a map flag for its spawn area.

### Discord
- The Discord logo next to your name and the button in the settings open the invite to the
  [Eorzean Ledger Discord](https://discord.gg/B4pgT3CVsd) in your browser.

### General
- An overview of every sync, with a **Sync everything** button.
- Website settings in game: which sections and Mentor stats your public profile shows.
- **Spoiler hiding**: optionally hides mounts, achievements and quests from patches past your
  furthest main scenario quest, in the plugin and on the website.

## Commands

| Command | Opens |
|---|---|
| `/el` or `/eorzeanledger` | The Eorzean Ledger window |
| `/el general` | The General tab |
| `/el mentor` | The Mentor tab |
| `/el mounts` | The Mounts tab |
| `/el achievements` (or `/el ach`) | The Achievements tab |
| `/el msq` (or `/el scenario`) | The Scenario tab |
| `/el fishing` (or `/el fish`) | The Fishing tab |
| `/el beastmaster` (or `/el bst`) | The Beastmaster tab |
| `/el settings` | The settings window |

## Installing

1. In game, open the Dalamud plugin installer (`/xlplugins`), go to **Settings**, then
   **Experimental**.
2. Under **Custom Plugin Repositories**, add:
   ```
   https://raw.githubusercontent.com/TheEorzeanLibrarian/eorzean-ledger-plugin/main/repo.json
   ```
3. Save, then find **Eorzean Ledger** under **All Plugins** and install it.

## Setup

1. On the [Eorzean Ledger website](https://eorzeanledger.com/), go to Settings and generate a
   **plugin token**.
2. In game, run `/el settings`.
3. Paste your plugin token, then **Verify connection**.
4. If you have Mentor clears from before the plugin, use **Try to read from achievements** (or
   type the count) and **Submit baseline**. This works once per character.
5. Play as usual. Runs, mounts, achievements and quest progress sync on their own; open `/el` to
   see them or to sync by hand.
