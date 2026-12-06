# Interest Calculator

![Interest Calculator logo](assets/logo.svg)

An offline calculator for overdue invoice interest and debit notes. The Windows app is built with C#, .NET 10, WinUI 3, and XAML. It has native controls and no WebView. The standalone `index.html` remains available for browser-only use.

## Native Windows app

Download the Windows ZIP from [Releases](https://github.com/Guddu1519/interest-calculator/releases), extract it, open the **Interest Calculator** folder, and double-click **Interest Calculator.exe**. Keep the **App** folder beside the launcher; it contains the required runtime files. No Python or browser is needed. The app automatically creates `Documents\\Interest Calculator Data\\interest-calculator-data.json`, and uses the same data format as the browser launcher. The app supports single and multiple bills, partial payments, saved and deleted PDNs, company settings, local backups, native printing, and party PDF export.

The EXE is currently unsigned. Windows SmartScreen may block a downloaded copy; a trusted signing certificate and reputation are required to avoid that warning. The app source is in [`native/`](native/) and the small launcher source is in [`launcher/`](launcher/). The ZIP groups the runtime files inside **App** to keep the main folder tidy.

## What it does

- Calculates simple interest for one bill or multiple invoices with partial payments.
- Supports invoice GST, interest GST, grace days, FIFO allocation, and Excel ledger paste.
- Creates debit notes with party and office print copies or a party PDF through the browser print dialog.
- Saves, searches, edits, reprints, moves deleted PDNs into Settings, and restores them locally.
- Lets each business save its own company name, address, GST number, phone numbers, email addresses, and logo in Settings.

## Browser edition

1. For automatic folder creation without the unsigned executable, download the [source ZIP](https://github.com/Guddu1519/interest-calculator/releases), extract it, and double-click `Start Interest Calculator.cmd`. Python 3 must already be installed. Keep its command window open while using the calculator. It opens your browser and automatically creates `Documents\Interest Calculator Data\interest-calculator-data.json` under your Windows user account.
2. If you do not have Python 3 or do not want to run a script, open `index.html` in Chrome or Edge. Select **Choose folder** once to grant the browser access to your chosen PC folder.
3. Select the gear at the top right. Enter your company details and logo, then select **Save company settings**. Select **Back** to return to the calculator.
4. Enter the bill, payment, and buyer details. Select **Save PDN**. Then choose **Print Both Copies**, **Save Party PDF**, or **New**.

The printed buyer block shows **M/S**, **Address**, and, when entered, **City & State**. Text entered in **Remarks** prints as **Note :** followed by that text.

For a single bill, the printed note shows one bill-level line when payments fully clear the invoice: **Total days** from bill date to the clearance date, and **Interest days** from the end of the grace period to the clearance date (zero if cleared before the due date). Partial payments are accumulated to find the clearance date; day counts are not repeated for each payment. If the bill is not fully cleared, the note states that instead of claiming a clearance date. The debit note number is bold, and the signature area leaves space between the company name and **Authorised Signatory**.

For multiple bills, the printed **Bill-wise interest details** table has separate **Total days** and **Interest days** columns for each bill. Total days is shown only once that bill is fully cleared under FIFO allocation.

Date fields accept `dd-mm-yyyy`. Dashes are added automatically as you type, for example `30-07-2026`.

### Windows SmartScreen warning

The older release executable is unsigned, so Windows may show **Windows protected your PC**. Use the source ZIP instead if you do not want to proceed past that warning. The Python launcher source is readable in `launcher.py`; `Start Interest Calculator.cmd` runs that file without installing a new executable. Windows security policy may still restrict downloaded scripts, and Python 3 must be installed. Do not disable SmartScreen system-wide.

If you prefer a browser-only file, open `index.html` in Chrome or Edge, then choose a local data folder. Automatic folder creation in the browser edition requires the Python launcher. The native WinUI app creates its folder automatically. Both unsigned executables may show a SmartScreen warning until they have a trusted code-signing certificate and reputation.

## Your data

All PDNs, company settings, and the uploaded company logo are saved together in `interest-calculator-data.json` on your PC. The Windows launcher creates its data folder automatically under Documents and runs a local server bound to `127.0.0.1` for the browser. No account, internet connection, or remote server is required. The standalone HTML option uses Chrome or Edge folder permission and lets you choose the folder.

With the standalone HTML option, the browser may ask you to choose the same folder again. Clearing browser site data may forget the folder permission, but it does not delete the JSON file. The launcher reads the same Documents data file each time it starts.

On the first connection, the app moves saved PDNs and company settings from an earlier browser-storage version into the JSON file, if it can access them at the same file location. Check the register after connecting. The **Export backup** button saves a second JSON copy containing active and deleted PDNs, company details, and the logo. **Restore backup** also accepts older PDN-only backups.

To move existing data from a previously opened `index.html` into the launcher, open the old HTML at its original location, select **Settings > Export backup**, then use **Settings > Restore backup** in the launcher. You may also restore an existing `interest-calculator-data.json` from a manually chosen folder. Browser storage at the old `file://` address is separate from the launcher's local address, so this import is needed once.

Keep personal data files outside the Git repository. The included `.gitignore` excludes the default data file and exported backups if they are placed beside the app.

The repository contains no built-in company identity or company logo. The project mark in `assets/logo.svg` identifies the calculator only; it is separate from the company logo on printed debit notes. User-uploaded logos are resized for storage and printed within the existing logo size limits.

## Deleted PDNs

Select **Delete** on a saved PDN to move it to **Settings > Deleted PDNs**. Deleted notes stay in the local data file and can be restored there. If the original PDN number is free, restoration uses it. If that number has already been assigned to a new note, the restored note receives the next available number. Its original party, invoices, payments, and calculations remain with it.

## Files

- `index.html` - the complete app; can run on its own after download.
- `launcher.py` - Windows launcher source using only the Python standard library; automatically creates and serves the Documents data file.
- `Start Interest Calculator.cmd` - starts the Python launcher on Windows when Python 3 is installed.
- `assets/icon.ico` - the calculator icon used by the Windows executable.
- `assets/logo.svg` - project mark used in this README. The app embeds its own copy for offline use.
- `LICENSE` - MIT license for the project.
- `interest-calculator-data.json` - created in the Documents folder by the launcher, or in your selected folder for standalone HTML; never included in this repository.

The Settings icon is from [Lucide](https://lucide.dev/) under its ISC license. Its license notice is included in `index.html`.

To build the legacy browser launcher executable from source: `python -m pip install pyinstaller`, then run `python -m PyInstaller --onefile --console --name InterestCalculator --icon assets/icon.ico --add-data "index.html;." --add-data "assets/logo.svg;assets" launcher.py` from this directory. Native app build instructions are in [`native/README.md`](native/README.md).

## License

MIT - see [LICENSE](LICENSE).
