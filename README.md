# ModernTextViewer

A clean text editor for Windows, for anyone who reads and edits text files, with dark mode, Markdown and Mermaid preview, HTML preview and PDF export.

[![License: MIT](https://img.shields.io/badge/License-MIT-green?style=flat-square)](LICENSE)

<!-- TODO screenshot: docs/images/hero.png
Dark mode, docs/demo/sample.md open in preview mode, with the whole Mermaid diagram visible. About 1600 px wide, under 500 KB.
When the file is ready, replace this comment with:
<img src="docs/images/hero.png" alt="ModernTextViewer in dark mode, showing a Markdown file as a formatted page with a Mermaid flowchart" width="100%">
-->

## What it does

Basic text editors often show Markdown, HTML and diagrams as raw code. Full code editors can be more than you need when you only want to read or change a document.

ModernTextViewer opens common text files in one simple window. For Markdown, HTML, Mermaid and Word files, one click switches between the text and a preview, and you can save the preview as a PDF.

## Download

**[See all downloads on the Releases page](https://github.com/dusancv22/ModernTextViewer/releases)**

The most recent build you can download is [v1.0.1](https://github.com/dusancv22/ModernTextViewer/releases/tag/v1.0.1), from August 2025. (v2.0.0 has a higher number but is an older build.) v1.0.1 includes the editor and Markdown preview. It does not include features added later, such as PDF export, HTML, Word and Mermaid preview, and NFO support. To get everything described on this page, [build it from source](#getting-started).

To run v1.0.1, download its zip file, extract all the files and open `ModernTextViewer.exe`. You need:

- Windows 10 or 11
- The [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0), which is not included in the zip
- The [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) for preview. Windows 11 includes it, and most Windows 10 PCs already have it.

## Features

These are the features in the current source code:

- **Switch between dark and light themes with one click.** Markdown, Word and Mermaid previews change color without reloading the page. HTML pages keep their own colors.
- **Read Markdown as a formatted page**, with tables, task lists and code blocks. Mermaid diagrams are drawn in Markdown files and `.mmd` files. Drawing them needs an internet connection.
- **View HTML files as web pages**, including local images, styles and scripts. The preview shows the last saved version of the file.
- **Save a PDF** of a Markdown, HTML, Word or Mermaid preview. Press Ctrl+P in the editor or use the PDF button, then choose "Save as PDF" in the print window.
- **Find and replace text**, one match at a time or all at once, with case-sensitive and whole-word options.
- **Save changes automatically** every 5 minutes, once the file has a name. Word files are left out, so auto-save never overwrites them.
- **Style text while you work** with bold, italic, underline, fonts and zoom. This styling is only on screen, because files are saved as plain text. You can also add clickable links, which are kept when you save (except in `.nfo` files).
- **Open common text formats** from the Open button or by dragging in a file: `.txt`, `.log`, `.csv`, `.json`, `.xml`, `.ini`, `.config`, `.cs`, `.srt`, `.nfo`, `.md`, `.markdown`, `.html`, `.htm` and `.mmd`. For Word files (`.doc` and `.docx`), the app reads the text but not the layout or images.

### Keyboard shortcuts

Use these in the text editor, not in the preview.

| Action | Shortcut |
|--------|----------|
| Save the current file (use the Save As button first for a new file) | Ctrl+S |
| Find and replace | Ctrl+F |
| Add or edit a link (select the text first) | Ctrl+K |
| Export to PDF | Ctrl+P |
| Bold, italic or underline the selected text | Ctrl+B, Ctrl+I or Ctrl+U |
| Undo | Ctrl+Z |
| Redo | Ctrl+Y or Ctrl+Shift+Z |
| Zoom in or out | Ctrl+Mouse Wheel |
| Select all | Ctrl+A |
| Cut, copy or paste | Ctrl+X, Ctrl+C or Ctrl+V |

## Screenshots

<!-- TODO screenshot: docs/images/themes.png
docs/demo/sample.md in preview mode, in light mode (left) and dark mode (right), with the same window size and scroll position. About 1600 px wide in total, under 500 KB.
When the file is ready, replace this comment with:
<img src="docs/images/themes.png" alt="The same Markdown document in light mode and dark mode, side by side" width="100%">

*The same document in light and dark mode.*
-->

<!-- TODO screenshot: docs/images/demo.gif
10 to 15 seconds, 800 to 1000 px wide, 10 to 15 fps, under 8 MB. Open docs/demo/sample.md, show the preview, switch theme, go back to the text, then use find and replace to change "draft" to "final".
When the file is ready, replace this comment with:
<img src="docs/images/demo.gif" alt="Switching theme, moving between text and preview, and using find and replace" width="100%">

*Switching theme, moving between text and preview, and using find and replace.*
-->

Screenshots are coming soon.

## How it works

The main window (`MainForm`) runs the editor, and `DocumentModel` keeps track of the open file. `FileService` reads and saves files. `PreviewService` turns Markdown and Mermaid files into a web page, which Microsoft's WebView2 browser component shows inside the app. HTML files open directly in WebView2.

```mermaid
flowchart LR
    Text[Text files] <--> FileService
    Word[Word files] --> Extract[Word text extraction]
    Extract --> FileService
    FileService <--> MainForm[MainForm: editor window]
    MainForm <--> DocumentModel[DocumentModel: open file]
    MainForm --> PreviewService[PreviewService: creates the page]
    PreviewService --> WebView2[WebView2: preview]
    Html[Saved HTML file] --> WebView2
    CDN[Mermaid.js from jsDelivr] --> WebView2
    WebView2 --> Print[Print window or PDF]
```

**Theme switching:** the preview used to reload the whole page to change theme, which took about 10 seconds. It now changes the colors in place, which takes about half a second or less. If that fails, the app reloads the page. These are approximate times from the project's development notes, where the slow times are for large documents. They are not from a formal benchmark.

## Tech stack

| Part | Technology |
|------|------------|
| App | C#, .NET 8, Windows Forms |
| Preview and PDF | Microsoft WebView2 (`Microsoft.Web.WebView2` 1.0.3351.48) |
| Markdown | Markdig 0.41.3 |
| Diagrams | Mermaid 11, loaded from the jsDelivr CDN |
| Older Word files (`.doc`) | DocSharp.Binary.Doc 0.20.0 |

Built with AI-assisted development (Claude). Architecture, review and testing by Dusan.

## Getting started

You need:

- Windows 10 or 11
- [Git](https://git-scm.com/downloads/win)
- The [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). A newer SDK also works if the .NET 8 Desktop Runtime is installed.
- The [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) for preview and PDF export

Get the code and build it:

```bash
git clone https://github.com/dusancv22/ModernTextViewer.git
cd ModernTextViewer
dotnet build
```

Run the app:

```bash
dotnet run
```

Or run it with the sample document already open, then click the eye button in the bottom toolbar to see the preview:

```bash
dotnet run -- docs/demo/sample.md
```

There is nothing to configure. `dotnet build` puts the app in `bin\Debug\net8.0-windows\`.

## Tests

There are no automated tests yet. [CLAUDE.md](CLAUDE.md) includes a checklist for testing by hand.

## Project structure

```text
ModernTextViewer/
├── Program.cs       Starts the app
├── src/
│   ├── Forms/       Main window and dialogs
│   ├── Models/      Open document and links
│   └── Services/    Files, previews, Word text and links
└── docs/
    └── demo/        Sample document
```

## Status and roadmap

The features listed above work in the current source code, but not all of them are in a downloadable release yet.

Current limits:

- Only one file can be open at a time.
- Theme, font and zoom settings are not remembered after you close the app.
- Text files other than `.nfo` are saved as UTF-8. The app does not detect binary files, so do not edit and save them.
- Links you add are stored in a comment at the end of the saved file. Avoid adding them to formats such as JSON or CSV, where the extra text can cause problems.

Planned:

- Tabs for several open files
- A list of recent files
- Saved settings
- Line numbers and basic syntax highlighting
- Automated tests

## License

[MIT](LICENSE)

---

Built by Dusan Cvetković. I build websites and small apps for businesses. [See my Upwork profile](https://www.upwork.com/freelancers/~0179899f9004c4dd00).
