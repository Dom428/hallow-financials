# Hallow Financials roadmap

## Done

| Version | What |
|---|---|
| 1.1 | A cleaner, calmer look matching Hallow Hub 2.28: text tabs with the accent underline, a More menu and a Settings button, calm number tiles, charts without wells and with fainter grids, line-free lists with hover rows, ghost buttons, rounded fields and switches, slim scroll bars and status bar; tabs fold into More in a narrow window. |
| 1.0 | The encrypted vault modelled on Hallow Keys (random data key, AES-256-GCM through CNG with a fresh nonce per save and the header as AAD; master password through Argon2id 256 MiB / 4 passes / 4 lanes, HKDF-mixed with a 128-bit Secret Key kept by DPAPI and shown once as the Emergency Kit; atomic write-through saves, `.bak`, one encrypted copy a day; Windows Hello unlock via DPAPI + UserConsentVerifier; auto-lock after 1-60 minutes idle and on Windows lock / sleep). Accounts (checking, savings, credit card, cash, loan, investment balance-only, custom) with a starting balance, a currency and known balances from statements. Import: CSV with a mapping wizard remembered per bank (header signature), date-format and decimal-comma detection, debit / credit columns, flip signs, live preview; an OFX / QFX parser for SGML and XML (several statements per file, PAYEE, ledger balances, masked account numbers); duplicate detection across imports (FITID, then amount + 3 days + description similarity, one match per existing transaction, sources kept apart); undo an import. SimpleFIN Bridge (optional): setup token claimed once, access URL kept only inside the vault, read-only sync of accounts and transactions. Categories with rules (contains / regex / amount range / account), learning from corrections ("always categorise like this?"), transfer pairing kept out of spending. Insights (by category, by month, month vs last month, top merchants), the subscription finder (weekly to yearly, missed payments tolerated, swinging amounts excluded, yearly cost, next date, mark as cancelled, make a bill), bills and reminders through Hub notify (dates only, also while locked), budgets with rollover, net worth over time, the 30 / 60 / 90-day cash-flow ESTIMATE, the Gamer view (stores, in-game currency, skins, gaming subscriptions per month / year / kind / platform), CSV export and encrypted backup / restore. Charts drawn in code with text equivalents and accessible names. Family link (ping, status without amounts or names, open, menu, invoke, lock, quit, `--cmd`, status.json), Hub tray hosting, accent and light / dark mode per the family spec, crash reports, updater, `--snap` with a made-up household |

## Later

| Idea | Why it isn't in 1.0 |
|---|---|
| 1.1 | A cleaner, calmer look matching Hallow Hub 2.28: text tabs with the accent underline, a More menu and a Settings button, calm number tiles, charts without wells and with fainter grids, line-free lists with hover rows, ghost buttons, rounded fields and switches, slim scroll bars and status bar; tabs fold into More in a narrow window. |
| Encrypted folder sync between PCs (like Hallow Keys' sync) | Keys' sync merges per-item revisions; doing that right for transactions, rules and imports needs its own design. 1.0 has the encrypted backup / restore instead. |
| Exchange rates for accounts in other currencies | Fetching rates means sending requests to a rates service; 1.0 keeps other-currency accounts separate (listed, not summed). A manual rate per currency could come first. |
| Split transactions | One purchase across two categories. |
| Investment holdings | Deliberately not in scope: balances only, no prices, no performance, no advice. |
| Hallow Hub card | Hub can already read `status.json` (locked, last import, bills due soon); a card is Hub's job. |
| Semi-monthly pay (1st and 15th) in the forecast | 1.0 reads it as "every 2 weeks", so the expected dates drift by a day or two. |
| Receipts / attachments | Would grow the vault a lot; later, with a size cap. |
