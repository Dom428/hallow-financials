# Hallow Financials

**Private personal finance on your PC.**

Part of the Hallow family of Windows apps. Hallow Financials keeps your accounts, spending, budgets, bills and subscriptions in one
**encrypted vault on this PC** - no account to make, no cloud, **no bank passwords**. Import the CSV, OFX or QFX files your bank's
website gives you (or, if you want, sync read-only through SimpleFIN Bridge), and see where the money goes. It never moves money,
never pays anything and never tells you what to buy or sell. Light and dark mode.

**New in 1.7:** a new look: neutral black or clean white, rounder corners, the pages as icons in a slim bar on the left (hover for the name).

**New in 1.6:** **receipts** and **your own exchange rates**. On the Transactions page every row has a small paperclip: click it, or **drop a
file on the row**, to keep pictures (JPG, PNG, WebP if Windows can read it) and PDFs with a purchase. They're encrypted with the vault's own
key but kept as **separate files beside it** (random names that say nothing), so the vault stays small and quick. Pictures are saved again
**without the location, camera and time** a phone hides in them, and scaled down when they're over 2400 pixels; PDFs are kept exactly as they
are, details inside them included. At most 10 MB each, 20 on a transaction, 500 MB in all. Look at a picture right there, **Save a copy...** (an
ordinary, readable file), or remove it with **Undo**; a removed receipt's file is deleted after 15 days, so Undo and the daily backups still work.
**Has a receipt** filters the list. A missing or damaged receipt never stops the vault opening. The encrypted backup and the off-PC backup
include the receipts (an encrypted backup with receipts needs 1.6 to restore; backups made before 1.6 restore as always).
**Settings > Exchange rates**: type what one euro (or pound, or yen) is worth in your home currency and the date it's from, and accounts in
that currency count in net worth, spending, budgets, insights, subscriptions and the forecast - always marked as **converted**, with the
rate and its date, and with a gentle hint once a rate is over 90 days old. Nothing is looked up online, the amounts themselves never change,
and earlier months use the same rate. Without a rate everything is as before: listed, not added.
Switches, tabs and option buttons work for screen readers and other accessibility tools.

**New in 1.5:** **split transactions** and **pay twice a month**. On the Transactions page, pick **Split across categories...** in a
transaction's category list and put each part in its own category (groceries and household things from one shop, say) - what's still
to put in a part is shown as you type, and **The rest** fills it in; the parts must add up to the transaction exactly. A split stays
**one row** with a **Split** marker that opens to show its parts, and budgets, Insights, the charts, the Gamer view, the category filter
and the CSV export count **each part in its own category** (balances and duplicates still see the one transaction the bank sent).
**Undo** is right there after each change, and **Remove split** puts it back in one category. The CSV export writes one line per part
with a shared id in a new **Split** column, and importing that file joins them again (older exports and banks' files load as before).
**Bills** is now **Bills, pay and reminders**: **Add pay** (or **Add to the schedule** on pay it found) for money coming in, and any bill
or pay can repeat **twice a month** - the 1st and 15th, the 15th and the last day, or any two days - and move off a weekend to **the
working day before (Friday)** or **after (Monday)**, optionally skipping US bank holidays too. Pay that already comes on the 1st and
15th is now found as twice a month (not every 2 weeks, so the forecast no longer drifts). The **forecast**, a new five-week
**calendar** on the Bills page and the **upcoming** lists all use it. Older versions and older phones still open the vault
(a twice-a-month bill reads as monthly there; pay on the schedule is skipped).

**New in 1.4:** **off-PC backup**. Settings > Off-PC backup > pick **a USB drive** (recognised by its own volume ID, whatever drive letter
it gets), **a NAS or network folder**, or any other folder. Hallow Financials then copies your **encrypted vault - exactly as it's stored,
never a readable export** - into a `Hallow Financials backups` folder there whenever it can be reached (a USB drive moments after it's plugged
in; otherwise at most once an hour), reads each copy back to check it, and keeps the newest 10 (5 / 10 / 20 / 30). **Back up now** is next to
it, and after 30 days without an off-PC backup it reminds you. A copy opens only with your master password and Secret Key - and since the
vault format is unchanged, older Hallow Financials versions open it too. **Restore from a backup** puts an earlier copy back (what you have
now is kept first, so it can be undone); on a new PC, the create-vault screen can start from a backup. **Change sync folder** (Settings >
Phone copy) copies the phone copy and its outbox to a new folder, checks them, switches, and tells you what to pick again on the phone -
the old folder is left as it was. Hallow Hub's family checkup can open it with the pipe's `open backup`.

**New in 1.3:** **expenses added on your phone** come in by themselves. Hallow Financials for Android 1.2's **Add expense** (amount, payee,
category, account, date, note) writes a sealed record into `Hallow Financials phone outbox.hfoutbox`, which this PC makes next to the phone copy.
While the vault is unlocked it reads the outbox (every minute and on unlock), checks each expense and adds it - marked **added on your phone**,
as an import of its own you can undo - or **holds** one that looks like a transaction already here (same account and amount within 3 days)
for you to **Add anyway** or **Dismiss**. Settings > Phone copy > *Expenses from your phone* lists them with **Undo**; the next phone copy
tells the phone what happened. When your bank's statement later brings the same purchase, it's recognised and not added twice. Nothing is
ever paid or moved; only your vault's key opens the records.

**New in 1.2:** a **phone copy** for **Hallow Financials for Android** (read only). Settings > Phone copy > pick a folder your phone can
reach - your OneDrive folder - and Hallow Financials writes `Hallow Financials phone copy.hkfin` there a few seconds after each change
(off until you turn it on). It holds only what the phone shows - accounts and balances, transactions, budgets, bills, subscriptions and
net worth; never the bank connection, rules, memos or import history - encrypted with AES-256-GCM under a key derived from the vault's
own data key, and it carries the vault's own key wrap: the phone needs your **master password and Secret Key**, exactly like a new PC.
No new secret, nothing weaker. **Write it now** and **Choose a different folder** are next to it; locking writes any change still waiting.

**New in 1.1.2:** Update prompts show the full version number (e.g. v1.4.1).

**New in 1.1.1:** Cleaner wording: Hallow's own names on everyday screens; the parts that power it are listed under Settings > About.

**New in 1.1:** a cleaner, calmer look matching Hallow Hub - page tabs along the top (Import, Gamer view and Categories & rules in
the ⋯ More menu, Settings behind the gear), calm number tiles, charts with fainter grids, lists without lines that light up under the
mouse, quiet buttons and slim scroll bars, in light and dark.

![Overview: net worth, spending this month by category, spending per month, bills and budgets (made-up household)](docs/overview.png)

## What it does

- **An encrypted vault**, built like [Hallow Keys](https://github.com/Dom428/hallow-keys)': a random 256-bit data key encrypts
  everything with **AES-256-GCM** (Windows CNG, a fresh nonce on every save, the whole header as associated data). The data key is
  wrapped by your **master password** (**Argon2id**, 256 MiB, 4 passes, 4 lanes) mixed with a **Secret Key** (128 random bits,
  `HF-XXXXXX-...`, kept on this PC with DPAPI and shown once as your **Emergency Kit**) through HKDF-SHA256 - so a copy of the vault
  file alone can't be attacked by guessing passwords. It **locks itself** after a few minutes without use (you pick: 1 minute to
  an hour) and whenever Windows locks or sleeps. Optional **Windows Hello** unlock. Saves are atomic (temp file, write-through,
  replace), keep the previous file as `.bak` and **one encrypted copy a day** (the newest 14) in `backups\`.
- **Accounts**: checking, savings, credit card, cash, loan, investment (balance only) and custom - each with a starting balance and
  a currency. Balances come from the starting balance, the transactions since, and any balance a statement or SimpleFIN gave.
- **Import**
  - **CSV** with a **column-mapping wizard**: date / description / amount *or* debit + credit / balance / memo, the date format
    (detected, changeable), decimal comma, "purchases are positive" - with a live preview of what each row becomes.
    It's **remembered per bank** (by the file's header row) and used automatically next time.
  - **OFX / QFX**, both the old **SGML** flavour (leaf tags never closed) and the **XML** one, with a parser written for it: bank
    and credit card statements, several in one file, ledger balances, `PAYEE` blocks, decimal commas. The account number is
    only kept as its last 4 digits.
  - **Duplicates are skipped across imports**: the same FITID, otherwise the same amount within 3 days with a similar
    description (merchant names, words, edit distance). Two real coffees on one day both come in. Any import can be undone.
  - **SimpleFIN Bridge (optional, off until you set it up)**: paste a setup token from simplefin.org (you sign in to your bank
    *there*); it's claimed once into an access address kept **only inside the encrypted vault**. **Sync** fetches your accounts and
    transactions read-only (pending ones skipped, duplicates skipped).
- **Categories**: Groceries, Dining, Bills, Rent/Mortgage, Transport, Shopping, Subscriptions, Games, Entertainment, Health,
  Utilities, Insurance, Travel, Income, Transfers and more. **Rules**: description contains / regex / amount range (optionally
  for one account) -> category. When you change a category it asks **"always categorise like this?"** and learns a rule; ones you
  set by hand never change. **Split transactions (1.5)**: one transaction across several categories, each part counted in its own.
  **Transfers between your own accounts** (money out of one, the same amount into another within a few
  days - card payments too) are paired and **kept out of spending and income**.
- **Insights**: spending by category (donut) and by month (bars), **month vs last month** per category, **top merchants** -
  every chart also lists its numbers as text and has an accessible description.
- **Subscription finder**: the same merchant, a similar amount, a regular interval (weekly to yearly; one missed payment is fine;
  amounts that swing, like fuel, aren't subscriptions). Each with its **yearly cost** and **next expected date**. **Mark as
  cancelled** and it stops counting; **Make a bill** turns it into a reminder. Rent and utilities are listed apart as regular bills.
- **Receipts (1.6)**: pictures and PDFs kept with a transaction, encrypted beside the vault, with a paperclip and a filter.
- **Your own exchange rates (1.6)**: one typed rate per currency, with its date. Converted with it: net worth, the overview, spending and income,
  budgets, insights, top merchants, the Gamer view, subscriptions, sums of bills and pay, the forecast and the total under the transaction list.
  Never converted: the amounts and balances themselves, the CSV export (real amounts with their currency), rules, duplicates and transfer pairing.
- **Bills, pay and reminders**: due dates (once, weekly, twice a month, monthly, quarterly, yearly - 1.5: twice a month on any two days,
  moved to the working day before or after a weekend or US bank holiday if you like), pay on a schedule, a five-week calendar, and a reminder a few days before through
  **Hallow Hub's notify** (or its own tray icon). The reminder says how many bills are due - never amounts or names - and works
  even while the vault is locked. **Reminders only: nothing is ever paid.**
- **Budgets** per category with progress bars (green / amber / red) and optional **rollover** of leftovers (overspending isn't carried).
- **Net worth over time** from your account balances at each month end (assets, debts, total), and per account.
- **Cash-flow forecast** for the next **30 / 60 / 90 days** from your checking, savings and cash: regular income, bills, recurring
  charges and (optionally) your average everyday spending - clearly labelled an **ESTIMATE**, never advice.
- **Gamer view**: games, **in-game currency** (V-Bucks, Robux, Riot points...), **skins** and **gaming subscriptions** (Game Pass,
  PS Plus, Discord Nitro, Nintendo Switch Online, EA Play...) from Steam, Epic, PlayStation, Xbox, Nintendo and more, found by
  merchant names - per month, per year, per kind and per platform.
- **Phone copy (1.2, optional)**: an encrypted, read-only copy for Hallow Financials for Android in a folder you pick (your OneDrive),
  rewritten a few seconds after each change. The file is `"HFPHONE\0"`, the vault's own key header (KDF, salt, vault id, Secret Key id,
  master wrap) and the written time, then AES-256-GCM (header as associated data) of the gzip'd contents under
  HKDF-SHA256(data key, vault id, "HallowFinancials phone copy v1") - so it opens only with your master password and Secret Key, and
  the phone's key can't open the vault itself. **1.3:** expenses the phone adds come back through one outbox file per phone next to it (sealed under a key
  derived from the phone key; this PC never rewrites a phone's outbox) and are checked, de-duplicated and added here - undoable - while unlocked.
- **Off-PC backup (1.4, optional)**: the encrypted vault file, byte for byte, on a USB drive (found by its volume ID), a NAS / network
  folder or any folder - automatic when reachable, every copy read back and compared, the newest N kept (only this vault's own
  `vault-<id>-<time>.hfvault` files are ever removed), **Back up now**, a reminder after 30 days, and **Restore from a backup** (the
  current vault is kept as `backups\before-restore-<time>.hfvault` first). It works while the vault is locked - no key is needed to copy it.
- **Export**: your transactions as **CSV** (spreadsheet formulas neutralised; a split is a line per part sharing an id in the Split column,
  and the CSV import joins them back), or the whole vault as an **encrypted backup** under a
  password you pick (Argon2id + AES-256-GCM) that **Restore** opens on any PC with just that password.

| | |
|---|---|
| ![Transactions with "always categorise like this?"](docs/transactions.png) | ![The CSV mapping wizard with a live preview](docs/import-csv.png) |
| ![Subscriptions with yearly cost and next date](docs/subscriptions.png) | ![The cash-flow forecast, labelled an estimate](docs/forecast.png) |
| ![The Gamer view](docs/gamer.png) | ![Insights in light mode](docs/insights-light.png) |

*All pictures show a made-up household (`--snap`), never real data.*

## What it never does

- Ask for or keep a **bank password**.
- **Move money**, pay a bill, trade or transfer anything.
- Give **investment advice**: it shows your own numbers and trends; it never recommends buying or selling anything. Investment
  accounts are balance only.
- **Send your data anywhere.** The only network use is the optional SimpleFIN sync you set up and the update check on GitHub. The
  phone copy (1.2, off unless you turn it on) is only written, encrypted, into the folder you pick. 1.3 reads the phone's sealed outbox from that same folder - nothing else. 1.4's off-PC backup (off unless you pick a place) only copies the already-encrypted vault file to the drive or folder you pick.

## Install

1. Download `Hallow.Financials.zip` from the [latest release](https://github.com/Dom428/hallow-financials/releases/latest).
2. Right-click the zip > Properties > **Unblock**, then Extract All.
3. Double-click `INSTALL.bat` (no admin needed). It installs to `%LOCALAPPDATA%\Programs\Hallow Financials`.

Your data stays in `%APPDATA%\HallowFinancials`: `vault.hfvault` (+ `.bak`), `receipts\` (encrypted), `backups\`, the Secret Key for this PC
(`secret-key-*.bin`, DPAPI) and `settings.json` (look, auto-lock, reminders, the phone copy folder, where off-PC backups go - nothing financial). Uninstalling keeps it.
Updates come from GitHub releases after you click Update; the download is checked against GitHub's SHA-256.

## The Hallow family

- Pipe `HallowFamily.Financials.<user>` (this Windows user only): `ping`, `status`, `open [backup|overview|accounts|transactions|import|
  insights|budgets|subscriptions|bills|networth|forecast|gamer|rules|settings]`, `menu`, `invoke <id>`, `lock`, `quit`.
  `HallowFinancials.exe --cmd "<line>"` sends a line and prints the reply.
- `status` / `status.json`: `{ "app":"Financials","version":"1.1","running":true,"vault":true,"locked":true,"lastImport":"2026-11-19",
  "billsDueSoon":2,"reminders":true,"autoLockMinutes":5,"hello":false,"look":"dark","startsWithWindows":false,"lastCrash":null,
  "offsite":{"on":true,"kind":"usb","last":"2026-12-01T09:30:00","state":"ok","syncOnly":false} }` - (1.4: `offsite` per the family's off-PC backup contract:
  kind `usb` / `nas` / `folder` / null, state `ok` / `due` / `failed` / `waiting` / `off`, syncOnly when the phone copy's sync folder is the only copy outside the PC) -
  **never amounts, merchants, account or bill names**.
- Hallow Hub hosts its tray icon ("one Hallow icon") and shows its bill reminders. The accent colour and light / dark follow
  `%APPDATA%\Hallow\theme.json` (or Settings > Look). Crash reports stay on this PC and never contain vault data.

## Build

Windows' own C# compiler (.NET Framework 4.8), nothing to install:

```powershell
.\build.ps1          # HallowFinancials.exe
.\build.ps1 -Tests   # + tests\FinancialsTests.exe
```

`tests\FinancialsTests.exe` runs ~550 checks with made-up data only: AES-256-GCM known answers, the RFC 9106 Argon2 and RFC 5869
HKDF vectors, the vault file (wrong password, tampering, nonces, the Secret Key, backups, Windows Hello via a stub), CSV mapping
(US, European, no header), OFX / QFX in four bank styles, duplicates, transfers, rules and learning, recurring charges on
synthetic histories, budgets, the forecast, net worth, bills, the Gamer view, SimpleFIN claim + sync against a local stand-in,
light-mode contrast, the phone copy (field by field against the PC's own numbers, wrong password / Secret Key, tampered, cut-off and other-format files, a password change, the folder write, the debounced write and the write on lock), the phone outbox and expenses from the phone (the file format, half-synced and conflict copies, sealed records, every check, held / add anyway / dismiss, undo, the answers in the phone copy, the bank's later row as a duplicate, and an expense end to end through a test copy), and off-PC backup (stand-in USB drives and a NAS as temp folders: found by volume ID under any letter, byte-for-byte copies that open like the vault, the read-back check, keeping the newest N without touching other files, waiting / due / failed, the status contract, restore of an earlier copy, Change sync folder copying and checking while the old folder stays byte-for-byte the same), split transactions (by category everywhere, the editor's sums, undo, never a transfer, the CSV export and import round trip, older files, the vault, backup and phone copy), twice-a-month pay and bills (the weekend and US bank holiday moves, the last day, rolling forward, finding pay on the 1st and 15th, the forecast not counting it twice, the phone copy), and the family pipe of a headless test copy (including a drive unplugged, plugged back in and backed up, the 30-day reminder and `open backup`). `HallowFinancials.exe --snap <folder>` renders every page in
dark and light with the made-up household, off-screen.

Icons: [Font Awesome Free](https://fontawesome.com) (CC BY 4.0).
