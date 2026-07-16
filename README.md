# Eorzean Ledger - Mentor Tracker

A [Dalamud](https://github.com/goatcorp/Dalamud) plugin for FFXIV that automatically tracks your
**Duty Roulette: Mentor** clears and submits them to your Eorzean Ledger account, so you don't
have to log every run by hand.

## What it does

- Detects when you queue and clear **Duty Roulette: Mentor** specifically (not just any duty
  cleared while flagged as a Mentor).
- Records the job you played the run on.
- Times the run.
- Detects **Cleared** vs **Disbanded**.
- Counts player commendations received, correctly on EN/DE/FR/JA clients.
- Offers a one-time **baseline import**: how many Mentor Roulette runs you'd already cleared
  before installing the plugin. It tries to read this from your in-game achievement progress
  first; if that doesn't resolve, you enter it manually.

## Installing

1. In-game, open the Dalamud plugin installer (`/xlplugins`), go to the **Settings** tab, then
   **Experimental**.
2. Under **Custom Plugin Repositories**, add:
   ```
   https://codeberg.org/TheEorzeanLibrarian/eorzean-mentor-plugin/raw/branch/main/repo.json
   ```
3. Save, then find **Eorzean Ledger - Mentor Tracker** under **All Plugins** and install it.

## Setup

1. On the Eorzean Ledger website, go to Settings and generate a **plugin token**.
2. In-game, run `/eorzeanmentor` (or the shorthand `/em`) to open the tracker window, then
   **Open Settings**.
3. Paste your API base URL (e.g. `https://your-domain.example/api`) and the plugin token, then
   **Verify connection**.
4. If you have prior clears, use **Try to read from achievements** (or type the count manually)
   and **Submit baseline**. This can only be done once per character.
5. Queue Mentor Roulette as normal - runs are submitted automatically.
