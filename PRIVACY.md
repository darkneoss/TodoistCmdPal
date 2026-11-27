# Privacy policy: Todoist for Command Palette

*Last updated: 2026-11-26*

Todoist for Command Palette is an unofficial, open-source extension. It is not affiliated with or endorsed by Doist.

## What the extension handles

- Your Todoist API token, stored in **plain text** in the package's `LocalState\settings.json` under `%LOCALAPPDATA%\Packages\<PackageFamilyName>`. It authenticates requests to Todoist.
- Quick Add text and task actions, sent to Todoist to create, complete or postpone tasks.
- Tasks, projects and labels returned by Todoist, cached in memory for display and discarded when the extension process closes.

## Where data goes

The extension's API requests go only to `https://api.todoist.com`. Opening a task launches the Todoist desktop app or the task page on `https://app.todoist.com` in your browser. Todoist's handling of data is governed by [Doist's privacy policy](https://doist.com/privacy).

## What the extension does not do

- No analytics or telemetry.
- No data or token sent to the developer or other third parties.
- No server operated by the extension.

## Removing your data

Remove your token from the extension settings or uninstall the package to delete its local settings. Regenerate your token at [Todoist's developer settings](https://app.todoist.com/app/settings/integrations/developer), especially after using the test kit on another PC.
