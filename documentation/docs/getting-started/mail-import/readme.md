---
description: "Automatically import attachments (for example GPX files) from one or more mailboxes over IMAP, on a cron schedule or fixed interval."
title: "Mail Import: import attachments from IMAP mailboxes"
sidebar_label: "Mail Import"
---

# Mail Import

Starsky can check one or more mailboxes (IMAP) and import the attachments with the normal import
pipeline. It replaces the former `starsky-tools/mail` Node.js script (removed). It runs inside the web
application, so no extra process or access token is needed.

Each account has its own provider, schedule and filters.

## Configuration

In `appsettings.json` (or with environment variables, for example
`app__MailImport__Accounts__0__Password`):

```json
{
  "app": {
    "MailImport": {
      "Accounts": [
        {
          "Id": "gmail-gpx",
          "Enabled": true,
          "Provider": "Gmail",
          "Username": "me@gmail.com",
          "Password": "app-password",
          "Mailbox": "INBOX",
          "RequiredLabel": "gpx",
          "Extensions": ["gpx"],
          "Cron": "0 */2 * * *",
          "LookbackHours": 60,
          "Structure": "/yyyy/MM/yyyy_MM_dd*/__\\g\\p\\x__yyyyMMdd_HHmmss_{filenamebase}.ext"
        },
        {
          "Id": "work-photos",
          "Enabled": true,
          "Provider": "Imap",
          "Host": "mail.example.com",
          "Port": 993,
          "Username": "photos@example.com",
          "Password": "secret",
          "SyncFrequencyMinutes": 15
        }
      ]
    }
  }
}
```

A minimal account, started manually only (no `Cron` or frequency):

```json
{
  "app": {
    "MailImport": {
      "Accounts": [
        {
          "Id": "icloud",
          "Enabled": true,
          "Provider": "ICloud",
          "Username": "me@icloud.com",
          "Password": "app-specific-password"
        }
      ]
    }
  }
}
```

The same account as environment variables (for example in Docker):

```bash
app__MailImport__Accounts__0__Id=icloud
app__MailImport__Accounts__0__Enabled=true
app__MailImport__Accounts__0__Provider=ICloud
app__MailImport__Accounts__0__Username=me@icloud.com
app__MailImport__Accounts__0__Password=app-specific-password
app__MailImport__Accounts__0__Extensions__0=gpx
```

| Setting | Default | Description |
|---|---|---|
| `Id` | | Unique name of the account (required) |
| `Enabled` | `false` | Enable this account |
| `Provider` | `Imap` | `Gmail`, `Outlook`, `ICloud`, `Yahoo` or `Imap` |
| `Host` / `Port` | preset / `993` | Required for `Imap`; overrides the preset |
| `UseSsl` | `true` | TLS on connect; when `false` STARTTLS is used if offered |
| `Username` / `Password` | | Login. Gmail needs an [app password](https://myaccount.google.com/apppasswords) |
| `Mailbox` | `INBOX` | IMAP folder to read |
| `Cron` | | Cron expression, takes priority over the frequency settings |
| `SyncFrequencyMinutes` / `SyncFrequencyHours` | `0` | Fixed interval when `Cron` is empty |
| `LookbackHours` | `60` | Only mails received in this period are checked |
| `RequiredLabel` | | Gmail only: the mail must have this label |
| `Extensions` | all | Only attachments with these extensions are imported |
| `Structure` | app default | Overrides the import structure |

An account without `Cron` and frequency is never run automatically, but can still be started
manually.

### Cron

Five fields (`minute hour day-of-month month day-of-week`), or six when it starts with seconds.
The server local time zone is used.

| Expression | Meaning |
|---|---|
| `0 * * * *` | every hour |
| `*/15 * * * *` | every 15 minutes |
| `30 7 * * 1-5` | 07:30 on weekdays |
| `0 3 * * *` | every night at 03:00 |

An invalid expression is logged and that account is not scheduled. It does not silently fall back
to the frequency settings.

## Duplicates

Mails are checked again on every run within `LookbackHours`. Attachments that are already in the
import history are skipped (`IgnoredAlreadyImported`), so overlapping runs do not create copies.

## API

- `GET /api/mail-import/status` - configured accounts (no credentials) and last results
- `POST /api/mail-import/sync` - start a sync of all enabled accounts now (returns 202, see `status`)
- `POST /api/mail-import/sync/{accountId}` - start a sync of one account now (returns 202, see `status`)

## Migrating from `starsky-tools/mail`

| Old environment variable | New setting |
|---|---|
| `IMAPUSER` / `IMAPPASSWORD` | `Username` / `Password` |
| hardcoded `imap.gmail.com` | `Provider: "Gmail"` |
| hardcoded `.gpx` and label `gpx` | `Extensions: ["gpx"]`, `RequiredLabel: "gpx"` |
| hardcoded 60 hours | `LookbackHours` |
| `Structure` header | `Structure` |
| `STARKSYURL` / `STARKSYACCESSTOKEN` | not needed, the import runs in-process |
| `STARKSYGEOURL` | not migrated yet, run the geo sync separately |
