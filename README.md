# Interest Calculator

![Interest Calculator logo](assets/logo.svg)

An offline, single-file calculator for overdue invoice interest and debit notes. Open `index.html` directly in a current desktop browser; there is no installation, account, server, or build step.

## What it does

- Calculates simple interest for one bill or multiple invoices with partial payments.
- Supports invoice GST, interest GST, grace days, FIFO allocation, and Excel ledger paste.
- Creates debit notes with party and office print copies or a party PDF through the browser print dialog.
- Saves, searches, edits, reprints, moves deleted PDNs into Settings, and restores them locally.
- Lets each business save its own company name, address, GST number, phone numbers, email addresses, and logo in Settings.

## Get started

1. Download this repository as a ZIP and extract it to a permanent folder.
2. Open `index.html` in Chrome or Edge.
3. Select **Choose folder** and pick a permanent folder on your PC for the data file. The app creates `interest-calculator-data.json` there.
4. Select the gear at the top right. Enter your company details and logo, then select **Save company settings**. Select **Back** to return to the calculator.
5. Enter the bill, payment, and buyer details. Select **Save PDN**. Then choose **Print Both Copies**, **Save Party PDF**, or **New**.

Date fields accept `dd-mm-yyyy`. Dashes are added automatically as you type, for example `30-07-2026`.

## Your data

All PDNs, company settings, and the uploaded company logo are saved together in `interest-calculator-data.json` in the folder you choose on your PC. The app does not upload them to GitHub or a server. Use Chrome or Edge, which can grant a local HTML file permission to read and write a chosen folder.

When you reopen the app, it may ask you to choose the same folder again. Clearing browser site data may forget the folder permission, but it does not delete the JSON file. The browser may remember only the folder handle, not a copy of your records. Keep the JSON file and the app in a stable location.

On the first connection, the app moves saved PDNs and company settings from an earlier browser-storage version into the JSON file, if it can access them at the same file location. Check the register after connecting. The **Export backup** button saves a second JSON copy containing active and deleted PDNs, company details, and the logo. **Restore backup** also accepts older PDN-only backups.

Keep personal data files outside the Git repository. The included `.gitignore` excludes the default data file and exported backups if they are placed beside the app.

The repository contains no built-in company identity or company logo. The project mark in `assets/logo.svg` identifies the calculator only; it is separate from the company logo on printed debit notes. User-uploaded logos are resized for storage and printed within the existing logo size limits.

## Deleted PDNs

Select **Delete** on a saved PDN to move it to **Settings > Deleted PDNs**. Deleted notes stay in the local data file and can be restored there. If the original PDN number is free, restoration uses it. If that number has already been assigned to a new note, the restored note receives the next available number. Its original party, invoices, payments, and calculations remain with it.

## Files

- `index.html` - the complete app; can run on its own after download.
- `assets/logo.svg` - project mark used in this README. The app embeds its own copy for offline use.
- `LICENSE` - MIT license for the project.
- `interest-calculator-data.json` - created in your selected folder when you connect it; never included in this repository.

The Settings icon is from [Lucide](https://lucide.dev/) under its ISC license. Its license notice is included in `index.html`.

## License

MIT - see [LICENSE](LICENSE).
