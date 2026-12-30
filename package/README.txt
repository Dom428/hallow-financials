HALLOW FINANCIALS - private personal finance on your PC

Your accounts, spending, budgets, bills and subscriptions in one encrypted vault on this PC.
No account to make, no cloud, no bank passwords. No admin needed.

HOW TO INSTALL
1. Right-click the zip > Properties > tick "Unblock" > OK
2. Right-click the zip > Extract All
3. Double-click INSTALL.bat (no admin needed)

WHAT'S NEW IN 1.7
- A new look: neutral black or clean white, rounder corners, the pages as icons in a slim bar on the
  left (hover for the name).

WHAT'S NEW IN 1.6
- Receipts: click the paperclip on a transaction, or drop a file on its row, to keep pictures (JPG,
  PNG, WebP if Windows can read it) and PDFs with it. They're encrypted like the vault, in separate
  files beside it. Pictures are saved again without the location, camera and time a phone hides in
  them, and scaled down when they're over 2400 pixels; PDFs are kept exactly as they are. At most
  10 MB each, 20 on a transaction, 500 MB in all. View, Save a copy (an ordinary, readable file), or
  remove with Undo (the file is deleted 15 days later). "Has a receipt" filters the list. The
  encrypted backup and the off-PC backup include them. A backup with receipts needs 1.6 to restore;
  older backups restore as always.
- Your own exchange rates: Settings > Exchange rates > type what one euro (pound, yen...) is worth in
  your home currency, and the date. Accounts in that currency then count in net worth, spending,
  budgets, insights and the forecast, marked as converted with the rate and its date; a gentle hint
  comes when a rate is over 90 days old. Nothing is looked up online and the amounts themselves never
  change. Without a rate those accounts are listed but not added, as before.
- Switches, tabs and option buttons work for screen readers and other accessibility tools.

WHAT'S NEW IN 1.5
- Split transactions: in a transaction's category list pick "Split across categories..." and put
  each part in its own category (groceries and household things from one shop). What's left to
  put in a part is shown as you type; the parts must add up to the transaction. A split stays one
  row with a "Split" marker that opens to show its parts. Budgets, Insights, the charts, the Gamer
  view, the category filter and the CSV export count each part in its own category. Undo is there
  after each change; "Remove split" puts it back in one category.
- The CSV export writes a split as one line per part sharing an id (a new "Split" column); importing
  that file joins them again. Older exports and your bank's files load as before.
- Pay twice a month: Bills is now "Bills, pay and reminders". Add pay (or "Add to the schedule" for
  pay it found), and any bill or pay can repeat twice a month - the 1st and 15th, the 15th and the
  last day, or any two days - and move off a weekend to the working day before (Friday) or after
  (Monday), optionally skipping US bank holidays. The forecast, a five-week calendar and the
  upcoming lists use it. Pay on the 1st and 15th is now found as twice a month, not every 2 weeks.

WHAT'S NEW IN 1.4
- Off-PC backup: Settings > Off-PC backup > pick a USB drive (recognised by its own ID, whatever
  drive letter it gets), a NAS or network folder, or any folder. Your encrypted vault - exactly as
  it's stored, never a readable export - is copied there whenever it can be reached, each copy is
  read back and checked, and the newest 10 are kept. Back up now; a reminder after 30 days without
  one. Copies open only with your master password and Secret Key.
- Restore from a backup: puts an earlier copy back (what you have now is kept first). On a new PC the
  create-vault screen can start from a backup.
- Change sync folder (Settings > Phone copy): copies the phone copy and its outbox to the new folder,
  checks them and switches; then pick both again on the phone. The old folder is left as it was.

WHAT'S NEW IN 1.3
- Expenses added on your phone (Hallow Financials for Android 1.2 > Add expense) come in by themselves:
  they arrive sealed through "Hallow Financials phone outbox.hfoutbox" next to the phone copy, are
  checked and added while the vault is unlocked ("added on your phone", undoable), or held when they
  look like a transaction already here (Add anyway / Dismiss). Settings > Phone copy lists them.
  Nothing is ever paid or moved.

WHAT'S NEW IN 1.2
- A phone copy for Hallow Financials for Android (read only): Settings > Phone copy > pick a folder
  your phone can reach (your OneDrive folder). "Hallow Financials phone copy.hkfin" is rewritten a
  few seconds after each change. Encrypted; the phone needs your master password and Secret Key,
  like a new PC. Only what the phone shows - never your bank connection, rules or import history.
  Off until you turn it on.

WHAT'S NEW IN 1.1.2
- Update prompts show the full version number (e.g. v1.4.1).

WHAT'S NEW IN 1.1.1
- Cleaner wording: Hallow's own names on everyday screens; the parts that power it are listed under Settings > About

WHAT'S NEW IN 1.1
- A cleaner, calmer look matching Hallow Hub: page tabs along the top (Import, Gamer view and
  Categories & rules in the ... More menu, Settings behind the gear), calm number tiles, charts
  with fainter grids, lists that light up under the mouse, quiet buttons and slim scroll bars.

WHAT'S NEW IN 1.0
- The first version: the encrypted vault, accounts, CSV / OFX / QFX import, optional SimpleFIN
  sync, categories that learn, insights, subscriptions, bills, budgets, net worth, a cash-flow
  estimate and the Gamer view. Light and dark mode.

WHAT IT DOES
- An encrypted vault, like Hallow Keys: your master password plus a Secret Key (shown once as your
  Emergency Kit), Argon2id and AES-256-GCM. It locks itself after a few minutes without use and
  when Windows locks or sleeps. Optional Windows Hello unlock. Every save is atomic, keeps a .bak
  copy and one encrypted backup a day (the newest 14).
- Accounts: checking, savings, credit card, cash, loan, investment (balance only) and custom, each
  with a starting balance and a currency.
- Import CSV (a column-mapping wizard that remembers each bank's layout), OFX and QFX statements
  from your bank's website. Duplicates are skipped (FITID, then date + amount + description).
- SimpleFIN Bridge (optional, off until you set it up): paste a setup token from simplefin.org to
  sync transactions read-only. Your bank sign-in happens on SimpleFIN's side, never here.
- Categories with rules (description contains / regex / amount range) that learn from your
  corrections ("always categorise like this?"). Transfers between your own accounts are found and
  kept out of spending.
- Insights: spending by category and month, month vs last month, top merchants - charts with
  their numbers in text too.
- Subscription finder: recurring charges with their yearly cost and next expected date; mark one
  as cancelled and it stops nagging.
- Bills and reminders: a note a few days before each due date (through Hallow Hub when it runs).
  Reminders only - nothing is ever paid.
- Budgets per category with progress bars and optional rollover of leftovers.
- Net worth over time, and a cash-flow forecast for 30 / 60 / 90 days - clearly an ESTIMATE.
- Gamer view: games, in-game currency, skins and gaming subscriptions (Game Pass, PS Plus, Nitro,
  Steam, Epic...) per month and per year.
- Receipts (pictures and PDFs) kept with a transaction, encrypted beside the vault.
- Your own typed exchange rates, so accounts in other currencies count in the totals.
- Off-PC backup of the encrypted vault to a USB drive, a NAS or any folder (optional).
- Export your transactions as CSV, or the whole vault as an encrypted backup with its own password.

WHAT IT NEVER DOES
- Ask for or keep a bank password.
- Move money, pay anything, or trade.
- Give investment advice: it shows numbers and trends, never what to buy or sell.
- Send your data anywhere. The only network use is the optional SimpleFIN sync you set up, and the
  update check on GitHub.

THE HALLOW FAMILY
Other Hallow apps can see only whether it's locked, the date of the last import and how many bills
are due soon - never amounts, merchants or names. "HallowFinancials.exe --cmd status" prints that.

Your data: %APPDATA%\HallowFinancials (the vault, its receipts and backups, settings). Uninstalling keeps it.
Icons: Font Awesome Free (CC BY 4.0) - see FontAwesome-LICENSE.txt.
