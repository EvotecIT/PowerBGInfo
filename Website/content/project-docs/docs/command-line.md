---
title: "Command-line tool"
description: "Render and deploy a PowerBGInfo JSON layout with one program: no PowerShell, no module and no .NET installation on the target computer."
layout: docs
---

`powerbginfo` draws a JSON layout and sets it as the wallpaper. It is one
file that needs neither PowerShell nor an installed .NET, so a fleet needs
two files, the program and your layout, plus any images the layout uses.

Use it when the layout holds built-in values, such as the
[live JSON layouts](../layouts-and-overlays/#live-json-layouts). Use the
PowerShell module when the wallpaper shows data that a script collects.

## Get the program

Releases on [GitHub](https://github.com/EvotecIT/PowerBGInfo/releases) carry
an archive for each platform:

| Platform | File |
| --- | --- |
| Windows | `powerbginfo-<version>-win-x64.zip`, `powerbginfo-<version>-win-arm64.zip` |
| Linux | `powerbginfo-<version>-linux-x64.tar.gz`, `powerbginfo-<version>-linux-arm64.tar.gz` |
| macOS on Apple silicon | `powerbginfo-<version>-osx-arm64.tar.gz` |

The Windows program is Authenticode-signed by Evotec. The macOS program is
not notarized, so macOS blocks a copy downloaded with a browser until you
allow it in **System Settings > Privacy & Security**.

## Try a layout

```powershell
# Write the image only; the desktop stays as it is.
powerbginfo layout.json --no-apply --directory C:\Temp\PowerBGInfo

# Set the wallpaper on every monitor.
powerbginfo layout.json --all-monitors
```

The path of each image goes to standard output. Warnings and errors go to
standard error.

## Commands

| Command | What it does |
| --- | --- |
| `render <layout>` | Draws a layout and applies it. A line that starts with a `.json` file or an option runs this command. |
| `validate <layout>` | Checks a layout without drawing it. |
| `tokens` | Lists the built-in values and what they show on this computer. |
| `doctor` | Shows what this desktop supports and which monitors were found. |
| `completion` | Writes the script that completes commands and options in your shell. |

`powerbginfo <command> --help` lists every option. The main ones for
`render`:

| Option | Meaning |
| --- | --- |
| `--all-monitors` | One image per monitor. A generated background is drawn at each monitor's own size; a layout with a fixed image keeps that image's size. The lock screen and other users' profiles get the primary monitor's image. If a Windows slideshow runs and the layout sets no `FilePath` or `Background` of its own, the slideshow is updated instead. |
| `--monitor <index>` | One monitor. `doctor` lists the indexes. |
| `--target <target>` | `wallpaper`, `logon-screen`, `both` or `file`, instead of the layout's own target. |
| `--no-apply` | Only write the image. |
| `--directory <directory>` | The folder for the image and chart history. With `--script`, a relative folder starts at the script's folder. |
| `--disable-wallpaper-slideshow` | Replaces a running Windows slideshow with still images. |
| `--log <file>` | Adds the start, warnings, images and errors of each run to a file. At 1 MB the file is renamed to `.old` and a new one starts. |
| `--script <file>` | Runs a PowerShell script that returns the layout. This needs PowerShell and the module. |

Names such as `%LOCALAPPDATA%` in a path are filled in, so they work in a
scheduled task.

## Check a layout before you deploy it

```powershell
powerbginfo validate layout.json --strict
```

`validate` reports:

- misspelled settings and value names, with the closest known name
- unusable colors
- images that do not exist, or that are in your own user profile
- text that holds your own computer's name, address or user name where
  each computer should show its own

The last one catches layouts exported from a script, where a value was read
once and stored as text. With `--strict` the exit code is `1` when anything
is found, so a build can stop.

## Deploy it on Windows

Put `powerbginfo.exe` and `layout.json` where standard users cannot change
them, for example `C:\Program Files\PowerBGInfo`. Then run it in each user's
session. This replaces the `$action` line in
[Task Scheduler](../task-scheduler/#step-1-register-the-per-user-task); the
triggers and the other settings stay the same:

```powershell
$folder = 'C:\Program Files\PowerBGInfo'
$arguments = "`"$folder\layout.json`" --all-monitors " +
    '--directory "%LOCALAPPDATA%\PowerBGInfo" ' +
    '--log "%LOCALAPPDATA%\PowerBGInfo\last-run.log"'
$action = New-ScheduledTaskAction -Execute "$folder\powerbginfo.exe" `
    -Argument $arguments
```

`--directory` matters here: users cannot write to `C:\Program Files`, so
each user's image goes to their own profile.

Windows 11 24H2 and later show no window when the task runs. Earlier
versions can show a console window for a moment.

## Exit codes

| Code | Meaning |
| --- | --- |
| `0` | Done. Warnings do not change this. |
| `1` | The run failed, or `validate --strict` found something. |
| `2` | The command line is wrong, such as a misspelled option. |
