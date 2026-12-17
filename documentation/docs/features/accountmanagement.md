---
description: "Manage users in Starsky: create accounts, set roles and permissions, and sign in to the self-hosted photo manager."
title: "User Account Management in Starsky"
sidebar_label: "Account management"
---

# Account management

For the web application it is possible to manage users

# When first running the Application

When using the Desktop application it is not needed to create a user.

When first running the application, your email and password will be used to create an account.
This account will be an admin account. (*)

# Create a new account

The account register page is public visible when there are no users in the database.

When there are users in the database, the account register page is not visible, unless
`app__IsAccountRegisterOpen` is set to `true`.

The email address must be valid and the password needs at least 8 characters.

![Account register](../assets/account_register_v050.jpg)

_Screenshot from: https://demo.qdraw.nl and account/register page_

When the account is created, the user will be redirected to the login page.

![Account login](../assets/account_login_v050.jpg)

_Screenshot from: https://demo.qdraw.nl and account/login page_

# Change password when already logged in

When you are logged in, you can change your password via the preferences page.

![Account login](../assets/account_preferences_v050.jpg)

_Screenshot from: https://demo.qdraw.nl and preferences page_

## Account management via the CLI

In case you have locked yourself out of the application, you can use the CLI to add yourself as an
admin user.
The CLI is a .NET application. It is possible to run it on Windows, Linux and Mac that are included
in the releases
Via the `starskyadmincli` it is possible to remove and add accounts.

Run it via your favorite terminal application. In Windows this can be PowerShell and macOS its the
Terminal application.

Go tho the folder where you extracted the release and run the following command:

```bash
starskyadmincli
```

If you start the commandline tools without any arguments, you will see the following options:

```
- What is the username/email?
```

Enter the email address of your account
If you account already exists you will see the following options:

- to toggle rights between user and admin
- to remove your account

If your account does not exist, you will be asked to create an account.
The same password policy applies as for the web application.

# Default Setting for creating new accounts

When creating a new account, the default settings are that you create a user, non admin account.
You can set the default role for new accounts via the appsettings.json file.
This is the `accountRegisterDefaultRole` setting. This setting can have two values: `user` or
`admin`.

```json
{
    "app": {
        "accountRegisterDefaultRole": "user"
    }
}
```

_Only this value in the form of the appsettings.json file, other settings are also needed_

## Related features

- [Configuration options](../getting-started/configuration/config-options.md): settings for the server
- [First steps](../getting-started/first-steps.md): set up your first account
