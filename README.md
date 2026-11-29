# Interest Calculator

![Interest Calculator logo](assets/logo.svg)

An offline, single-file calculator for overdue invoice interest and debit notes. Open `index.html` directly in a current desktop browser; there is no installation, account, server, or build step.

## What it does

- Calculates simple interest for one bill or multiple invoices with partial payments.
- Supports invoice GST, interest GST, grace days, FIFO allocation, and Excel ledger paste.
- Creates debit notes with party and office print copies or a party PDF through the browser print dialog.
- Saves, searches, edits, reprints, deletes, exports, and restores PDN records locally.
- Lets each business save its own company name, address, GST number, phone numbers, email addresses, and logo in Settings.

## Get started

1. Download this repository as a ZIP and extract it to a permanent folder.
2. Open `index.html` in Chrome or Edge.
3. Select the gear at the top right. Enter your company details and logo, then select **Save company settings**. Select **Back** to return to the calculator.
4. Enter the bill, payment, and buyer details. Select **Save PDN**. Then choose **Print Both Copies**, **Save Party PDF**, or **New**.

Date fields accept `dd-mm-yyyy`. The number is added automatically as you type, for example `30-07-2026`.

## Your data

The app runs locally. PDNs and company settings are stored in the browser's local storage, not in this repository or a cloud account. Keep using the same `index.html` location and browser profile to see the same saved data. Use **Settings ? Export backup** regularly for PDN records. The backup file does **not** contain company settings or the logo; those must be entered again on a different computer.

The repository contains no built-in company identity or logo. The project mark in `assets/logo.svg` identifies the calculator only; it is separate from the company logo on printed debit notes. User-uploaded logos are resized for local storage and printed within the existing logo size limits.

## Files

- `index.html` ? the complete app; can run on its own after download.
- `assets/logo.svg` ? project mark used in this README. The app embeds its own copy for offline use.
- `LICENSE` ? MIT license for the project.

The Settings icon is from [Lucide](https://lucide.dev/) under its ISC license. Its license notice is included in `index.html`.

## License

MIT ? see [LICENSE](LICENSE).
