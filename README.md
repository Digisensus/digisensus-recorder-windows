# Digisensus Recorder: free call recorder and AI meeting notes for Windows

**A free, open source call recorder and bot-free AI meeting note taker for Windows.** Record Zoom, Google Meet, Microsoft Teams, WhatsApp and phone calls with no bot joining the meeting, then get transcripts that show who said what and AI meeting notes with the decisions and next steps. In a meeting with several participants each speaker is told apart, and you can give them names.

Recordings stay on your PC. Made by [Digisensus.com](https://digisensus.com). Digisensus Recorder is also available [for Mac](https://github.com/Digisensus/digisensus-recorder).

![Digisensus Recorder, a call recorder for Windows: a day of recorded calls with AI meeting notes for a Google Meet call](docs/screenshots/main-day.png)

<table>
  <tr>
    <td><img src="docs/screenshots/main-transcript.png" alt="Call transcript on Windows that shows who said what, split into you and them, with timestamps and named speakers"></td>
    <td><img src="docs/screenshots/main-all.png" alt="All recorded Zoom, Meet, Teams and phone calls, filtered by app and tag, with a searchable transcript archive"></td>
  </tr>
  <tr>
    <td align="center">Transcripts that show who said what</td>
    <td align="center">Every call, searchable</td>
  </tr>
  <tr>
    <td><img src="docs/screenshots/transcript-search.png" alt="Search inside a call transcript: matches highlighted, with the speakers' names beside each line"></td>
    <td><img src="docs/screenshots/free-calls.png" alt="Get your calls transcribed, free: try 3 calls with no sign-up, 100 languages, up to 3 hours a day with an email sign-in, recordings never used to train AI models"></td>
  </tr>
  <tr>
    <td align="center">Search inside a transcript</td>
    <td align="center">Free transcripts, no sign-up for the first 3 calls</td>
  </tr>
</table>

**[Download for Windows](https://recorder.digisensus.com/download?platform=windows)** (Windows 11, or Windows 10 version 2004 or later, 64-bit). The installer is signed, needs no administrator rights, and the app keeps itself up to date. More on [digisensus.com](https://digisensus.com/call-recorder-mac/).

Calls are recorded with the other side on the left channel and your microphone on the right, as an Ogg Opus file that stays on your computer.

You choose which apps are recorded. Known call apps and meetings in a browser start by themselves, a YouTube video or a Google voice search never does, and the app asks once about any other app that uses the microphone. “Never record” is one click in the banner, and every choice is in Settings › General. To tell a meeting from another website, the app reads the titles of the browser's windows on your computer; they are not sent anywhere.

## Transcripts and summaries

Recording is free with no account, and nothing is uploaded unless you ask for a transcript or set up Submit Calls. Try Digisensus on your first 3 calls with no sign-up and no email; after that it stays free, up to 3 hours of transcripts a day, once you sign in with your email (no password). Digisensus transcribes calls in [100 languages](docs/screenshots/languages.png) and detects the language by itself. When several people speak on the other side, a transcript made by Digisensus tells them apart as Speaker 1, Speaker 2 and so on, and you can give each of them a name. Or use your own server (any OpenAI-compatible speech-to-text and chat server, such as Ollama or LM Studio), or a cloud AI provider with your own API key. Or skip AI entirely.

**Submit calls to your own system.** Settings › Submit Calls sends a call's audio file to any HTTP endpoint that takes uploads, by itself when the call ends or when you press Submit. You enter the address, an optional bearer token and your own JSON; `{{call_timestamp}}` becomes the start of the call (ISO 8601, with the time zone) and `{{app_name}}` the app or meeting service. The request is a `multipart/form-data` POST with the audio in a field you name (Ogg Opus, not a link), and the JSON either as a form field for each key (`metadata[app]`) or whole in one field. Each call carries an `Idempotency-Key` header, so your endpoint can recognise a repeated upload. It is off until you turn it on, and calls have no Submit button until then.

Every 15 minutes while it runs, the app checks for messages from Digisensus, sending its version, the Windows version and how it was installed (the installer, winget or the Microsoft Store). While you are not signed in, it also asks at launch whether the free calls are offered where you are, with the same details. Unless you turn off Settings › Advanced › Share usage statistics, the message check also carries an identifier derived from your PC (a one-way hash, not a serial number), whether the app just started, the PC model and processor, your preferred language, the language the app is shown in and which AI service you chose (Digisensus, your own or none, and for your own the kind, such as Ollama or OpenAI, never its address or key). The free calls are counted per computer, so starting them sends that identifier and the PC's name even when usage statistics are off. Recordings, transcripts and notes are never part of any of this.

## Layout

| Project | What it is |
|---|---|
| `src/DigisensusRecorder.Audio` | Ogg Opus reading and writing, the stereo capture file, levelling and crosstalk removal. Portable. |
| `src/DigisensusRecorder.Core` | Library database, account, transcription and summary clients, exports. Portable. |
| `src/DigisensusRecorder.Capture` | Recording one app's audio and the microphone, and noticing when a call starts. Windows 10 (version 2004 or later) and Windows 11. |
| `src/DigisensusRecorder.App` | The app: window, tray icon, recording and the library (WPF). Windows only. |
| `src/DigisensusRecorder.Cli` | The `recorder` command and its MCP server for AI agents; it talks to the running app. |
| `src/DigisensusRecorder.Probe` | A console program for trying capture and call detection on a Windows machine. |
| `tools/DigisensusRecorder.Localize` | Turns the String Catalog into the app's language files. |

## Building

You need the .NET 11 SDK. The Audio and Core projects and their tests build and run on Windows, macOS and Linux; the Capture and Probe projects compile anywhere and run on Windows 10 (version 2004 or later) and Windows 11.

```sh
dotnet build
dotnet test
```

## Running the app

```sh
dotnet publish src/DigisensusRecorder.App -c Release -r win-x64 --self-contained -o dist/app-win-x64
```

Copy the folder to a Windows machine and start `DigisensusRecorder.exe`. Recordings go to `Music\Digisensus Recorder`, the library and the log to `%LOCALAPPDATA%\Digisensus Recorder`.

## Building the installer

```sh
./package.sh
```

Needs NSIS (`makensis`). It writes `dist/Digisensus-Recorder-<version>-<build>-win-x64-setup.exe`, a per-user installer that needs no administrator rights. Set `RID=win-arm64` for Windows on ARM. An installer built this way is not signed, so Windows warns before running it.

## Releases and code signing

The installers we publish are built by GitHub Actions from this repository ([.github/workflows/release.yml](.github/workflows/release.yml)) and signed with Microsoft's [Artifact Signing](https://learn.microsoft.com/azure/artifact-signing/) service, so Windows shows Digisensus as the publisher. A release goes through these steps:

1. A tag `v<version>` starts the workflow on a GitHub-hosted Windows runner. It runs the tests, publishes the app files and makes the uninstaller.
2. The programs and libraries of this project (`DigisensusRecorder.exe`, `recorder.exe`, their `.dll` files and `Uninstall.exe`) are signed. The libraries of other projects that ship with the app are left as their authors published them.
3. The installer is built from those files and signed as well.

The workflow signs in to Azure with a short-lived token that GitHub issues for the run, so no signing key or password is stored here. Without the signing settings (a fork, for instance) it builds the same installer unsigned. The build in the Microsoft Store is signed by the Store instead.

An update is checked a second time by the app itself, against the update key (see [Updates](#updates)).

## Package managers

The installer is the same file for every way of getting the app. A package manager tells it who it is with `/SOURCE=<name>`: on a first install the installer keeps the name, and the app then says so in the check described above (an update never changes it). `packaging/winget.sh <version> <build> <setup.exe>` writes the [winget](https://learn.microsoft.com/windows/package-manager/) manifest of a release, which passes `/SOURCE=winget`; with `SUBMIT=1` it also opens the pull request to [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs) through the GitHub CLI.

## Updates

A copy installed by the setup program asks `recorder.digisensus.com` once a day for a newer build, downloads the installer, checks its length, SHA-256 and Ed25519 signature against the key built into the app, and installs it when the app has been idle for a while. A copy run from a build folder never updates itself. `UPDATE_PUBLIC_KEY=<base64>` for `package.sh` builds with another key.

## Trying capture on Windows

```sh
dotnet publish src/DigisensusRecorder.Probe -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o dist/probe
```

Use `-r win-arm64` for Windows on ARM. Then, on the Windows machine:

```
recorder-probe selftest
recorder-probe sessions
recorder-probe detect 60
recorder-probe record call.ogg --app msedge --seconds 20
```

`selftest` plays a short tone and checks that the program's own sound and the microphone are both recorded, first capturing only its own audio and then everything the output device plays (the fallback for a Windows where per-app capture doesn't work). `sessions` lists the apps that have the microphone open. `detect` reports a call starting and ending. `record` writes one app on the left channel and the microphone on the right.

## Languages

The app is available in 25 languages. `src/DigisensusRecorder.Core/Language/Strings` holds one JSON file per language, generated from the String Catalog that the [Mac repository](https://github.com/Digisensus/digisensus-recorder) keeps (`Resources/Localizable.xcstrings`), so don't edit them by hand. When the catalog changes, run this from the repository root:

```sh
dotnet run --project tools/DigisensusRecorder.Localize -- convert path/to/Localizable.xcstrings
dotnet run --project tools/DigisensusRecorder.Localize -- report path/to/Localizable.xcstrings strings-report.txt
```

`convert` rewrites the JSON files. `report` lists the strings in the Windows code that the catalog doesn't have and the catalog strings the Windows code doesn't use.

Text that only the Windows app has ("Show in File Explorer", "On this PC") is translated by hand in `src/DigisensusRecorder.Core/Language/WindowsStrings`, one JSON file per language in the same format. A test fails when a string in the code is missing from a language.

Arabic and Hebrew lay the windows out right to left. Call titles, summaries, transcripts and notes follow the direction of their own text, and the player always runs left to right.

## License

Digisensus Recorder is licensed under the [GNU General Public License version 3](LICENSE), with additional terms under section 7 set out in [NOTICE](NOTICE). In short: you may use, study, change and share it, and works based on it stay open source under the same terms. They must keep the attribution "Based on Digisensus Recorder by Digisensus.com", with a link to https://digisensus.com, in their legal notices (in this app, Settings › License). They must also not present themselves as the official app or use the Digisensus name and logos as their own branding.

The Windows app is built on these open source projects, whose licenses are in [src/DigisensusRecorder.App/Licenses](src/DigisensusRecorder.App/Licenses) and ship in the `Licenses` folder next to the app:

| Project | Used for | License |
| --- | --- | --- |
| [Concentus](https://github.com/lostromb/concentus) | Audio compression (Opus) | BSD 3-Clause |
| [SQLite](https://sqlite.org) | Recording library, transcripts and search | Public domain |
| [Microsoft.Data.Sqlite](https://github.com/dotnet/efcore) | Recording library, transcripts and search | MIT |
| [SQLitePCLRaw](https://github.com/ericsink/SQLitePCL.raw) | Recording library, transcripts and search | Apache-2.0 |
| [.NET](https://github.com/dotnet/runtime), WPF and Windows Forms | Runs the app and draws its windows | MIT |
| [CsWin32](https://github.com/microsoft/CsWin32) | Connects the app to Windows audio | MIT |
