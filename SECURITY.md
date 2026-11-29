# Reporting a security issue

If you've found a security issue in EternalDownpatcher, please report it privately. On the repository's **Security** tab, use **Report a vulnerability** if the option is available. Keep the details private while I look into it.

Tell me which version of EternalDownpatcher and Windows you used, what happened, and how I can see the problem on my machine. An exact error message or a few relevant log lines usually help more than a full log. I review reports for the latest public release. If you found the issue in an older build, mention the version. I'll check whether it affects the current release and publish a fix when one is ready.

## What happens to your Steam login

EternalDownpatcher uses a Steam account that owns DOOM Eternal. When DepotDownloader asks for the password, the app sends it through standard input. The password stays out of the command line and the settings file. Enter any Steam Guard code in the separate prompt. The app uses it for that sign-in and leaves it out of the saved settings.

**Remember Steam account name** saves just the account name in the app's settings. To erase it, clear the checkbox under **Settings → Downpatcher** and click **OK**. At startup, the app also removes sign-in fields left by older releases without decrypting them.

DepotDownloader keeps its own Steam session through its `-remember-password` option. Clearing the saved account name in EternalDownpatcher leaves that session active. If a password or session token has leaked, change the Steam password and sign out of other devices through Steam. A file removed from a release may still exist in someone's downloaded copy.

## Sharing a log

Review the lines you plan to send. Remove account names, personal folder paths and other identifying details. Keep passwords, Steam Guard codes, tokens, cookies and complete DepotDownloader sign-in logs private.
