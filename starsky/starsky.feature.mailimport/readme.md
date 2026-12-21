# starsky.feature.mailimport

Imports attachments from IMAP mailboxes with the normal import pipeline (`IImport`).
User documentation: `documentation/docs/getting-started/mail-import/readme.md`.

- `IMailImportClient` / `IMailImportSession`: the mailbox, implemented by MailKit
  (`MailKitMailImportClient`). Tests use `FakeMailImportClient`.
- `MailImportService`: one sync per account, locks per account, skips attachments already handled.
- `MailImportScheduledService`: one loop per account, next run from `Cron` (NCrontab) or the
  frequency settings.
- `MailImportController`: `api/mail-import` status and manual sync.
- Settings live in `starsky.foundation.platform/Models/MailImportSettings.cs`.

Dependencies: MailKit (IMAP + MIME) and NCrontab (cron parsing).
