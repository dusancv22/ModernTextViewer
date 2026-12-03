# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

ModernTextViewer is a Windows Forms application built with .NET 8.0 that provides a modern text viewing and editing experience with features including:
- Dark/light mode support; Markdown, Word and Mermaid previews switch theme without a page reload
- Auto-save functionality (5-minute intervals)
- Support for multiple file formats (.txt, .log, .csv, .json, .xml, .ini, .config, .cs, .srt, .md, .markdown, .html, .htm, .nfo, .mmd), plus text extraction from .doc and .docx (Quick Save and auto-save never overwrite the Word file)
- NFO file support with automatic encoding detection (CP437 for ASCII art, Windows-1251 for Cyrillic content)
- Mermaid diagram support: visual rendering in preview mode for `.mmd` files and ```mermaid fenced code blocks in Markdown, with auto-detection in mixed content
- Preview/raw mode toggle for Markdown, HTML, Word, and Mermaid files with WebView2-powered HTML rendering
- PDF export functionality for Markdown, HTML, Word-derived, and Mermaid content using WebView2's browser print dialog
- Custom borderless window with P/Invoke-based dragging and resizing
- Font customization and zoom (Ctrl+Scroll only; there are no Ctrl+Plus/Minus shortcuts)
- Find/Replace dialog with case-sensitive and whole-word options (no regex search)
- Hyperlink management with Ctrl+K shortcut

## Build and Development Commands

```bash
# Build the project
dotnet build

# Run the application
dotnet run

# Build in Release mode
dotnet build -c Release

# Clean build artifacts
dotnet clean

# Publish for Windows (self-contained; app code in one .exe, with some native DLLs beside it)
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

## Architecture

The application follows a Model-View-Service pattern with these key components:

### Core Structure
- **Entry Point**: `Program.cs` - Initializes Windows Forms and launches MainForm
- **Main UI**: `src/Forms/MainForm.cs` (~3400 lines) - Central form handling all UI interactions, window management, keyboard shortcuts, and WebView2 integration
- **Data Model**: `src/Models/DocumentModel.cs` - Document state management including content, dirty tracking, preview mode state, and file metadata
- **Services**:
  - `FileService.cs` - Async file I/O with UTF-8 encoding (no BOM), NFO encoding detection (CP437/Windows-1251), and line ending normalization
  - `PreviewService.cs` - Markdown-to-HTML conversion with theme-aware CSS generation
  - `DocxPreviewService.cs` - Text extraction from `.docx` files
  - `DocPreviewService.cs` - Text extraction from `.doc` files (Word 97-2003), through an in-memory `.docx` conversion
  - `HyperlinkService.cs` - Hyperlink metadata in saved files and hyperlink clipboard formats (RTF and HTML)

### Window Management Architecture
- Custom borderless window using P/Invoke for `SendMessage` API
- Manual implementation of window dragging (title strip on the left edge) and resizing (border detection)
- Resize border detection with 8-pixel zones on all edges
- Custom minimize/maximize/close buttons with hover effects

### WebView2 Integration
- Lazy initialization on first preview request
- 10-second initialization timeout with error handling
- JavaScript injection for theme switching without page reloads (HTML file previews keep their own colors)
- Cached CSS generation for performance optimization
- Fallback to full HTML regeneration if JavaScript injection fails
- Browser print dialog via ShowPrintUI() for PDF export
- Print-optimized CSS styling for clean PDF output

## Key Implementation Details

### Critical Code Patterns

1. **Build Warnings**: A full rebuild gives 0 warnings (checked with .NET SDK 9.0.101)
2. **Assembly Version Conflict**: WebView2's unused WPF assembly causes a WindowsBase version conflict (4.0.0.0 vs 5.0.0.0) - `NoWarn` in `ModernTextViewer.csproj` hides the MSB3277 warning
3. **Undo/Redo System**: Custom stack-based implementation tracking text, hyperlinks, and selection state
4. **Auto-save Timer**: 5-minute interval, only saves when the document has a file path, document.IsDirty is true, and it isn't a Word file
5. **Font Size Constraints**: 4pt minimum, 96pt maximum, enforced in zoom operations

### Event Handling Flow
1. Text changes trigger `TextBox_TextChanged` → sets document dirty → updates word count
2. Keyboard shortcuts handled in `ProcessCmdKey` (Ctrl+S, Ctrl+F, Ctrl+Z, Ctrl+Y, Ctrl+Shift+Z, and Ctrl+B/I/U for selected text) and in `TextBox_KeyDown` (Ctrl+K and Ctrl+P, when the editor has focus)
3. WebView2 navigation events managed asynchronously with proper error boundaries
4. Timer-based debouncing for hyperlink updates (250ms delay)

### Theme System
- Dark mode colors: Background #1E1E1E, Foreground #DCDCDC, Toolbar #2D2D2D
- Light mode colors: White background, black text, WhiteSmoke toolbar (the editor's right-click menu uses system colors)
- Markdown, Word and Mermaid previews use CSS custom properties to switch theme in place
- JavaScript-based theme updates via `ExecuteScriptAsync()`

## Dependencies and Requirements

### NuGet Packages
- **Markdig v0.41.3**: Full-featured markdown parser with GitHub-flavored markdown support
- **Microsoft.Web.WebView2 v1.0.3351.48**: Chromium-based web view for HTML rendering
- **DocSharp.Binary.Doc v0.20.0**: Converts legacy `.doc` files so their text can be extracted

### System Requirements
- .NET 8.0 Desktop Runtime (not needed for self-contained builds)
- Windows 10 version 1809+ (for WebView2)
- WebView2 Runtime for preview and PDF export (included with Windows 11; most Windows 10 PCs already have it)

## Common Development Tasks

### Adding New Keyboard Shortcuts
1. For a shortcut that doesn't depend on editor focus, add a check in `ProcessCmdKey` and return `true`
2. For an editor-only shortcut, add a check in `TextBox_KeyDown` using the modifier keys (e.Control, e.Shift, e.Alt)
3. In `TextBox_KeyDown`, set `e.Handled = true` (and `e.SuppressKeyPress = true` if the editor should ignore the key)
4. Update README.md keyboard shortcuts table

### PDF Export Implementation
- **Toolbar Integration**: PDF export button (📄) is seventh from the left, between Preview Toggle and A4 Resize
- **File Type Detection**: Uses `DocumentModel.SupportsPreview()` (Markdown `.md`/`.markdown`, HTML `.html`/`.htm`, Word `.doc`/`.docx`, and Mermaid `.mmd`)
- **Button State Management**: `UpdatePdfExportButtonState()` enables/disables button based on preview support or active preview mode
- **Export Handler**: `PdfExportButton_Click` automatically switches to preview mode if needed
- **WebView2 Integration**: Calls `ShowPrintUI()`, which opens the browser print preview dialog
- **Print CSS**: Enhanced PreviewService with print-optimized styles for better Markdown output (HTML uses its own styling)
- **Keyboard Shortcut**: Ctrl+P triggers PDF export when the editor has focus (handled in `TextBox_KeyDown`)
- **Error Handling**: Proper error boundaries for WebView2 print operations

### Modifying Theme Colors
1. Update the dark color fields in `MainForm` (`darkBackColor`, `darkForeColor`, `darkToolbarColor`). Light colors are set directly in the code, including in the `Initialize...` methods
2. Update `RefreshThemeAsync()`, `UpdateUIComponents()` and the text color methods in `MainForm`, and `ApplyTheme()` in each dialog
3. Update `GenerateUniversalCSS()` in `PreviewService` for preview mode
4. Test theme switching in both raw and preview modes

### Working with WebView2
1. Always check `isWebViewInitialized` before WebView2 operations
2. Use try-catch around all WebView2 async operations
3. Implement timeouts for initialization (see `InitializeWebView()`)
4. Test with WebView2 Runtime uninstalled to verify error handling

### File Format Support
1. Preview/PDF support is controlled by `DocumentModel.SupportsPreview()` (currently `.md`, `.markdown`, `.html`, `.htm`, `.doc`, `.docx`, `.mmd`). An unsaved document with text can also be previewed as Markdown
2. Markdown preview uses `PreviewService.GenerateUniversalThemeHtml()` to build themed HTML
3. HTML preview navigates WebView2 directly to the local file URI so relative assets (CSS/JS/images) resolve
4. Word preview uses `DocxPreviewService` (`.docx`) or `DocPreviewService` (`.doc`) to extract plain text, then treats it as Markdown for preview/export
5. Mermaid diagram files (`.mmd`) use `PreviewService.GenerateMermaidFileHtml()` which auto-detects diagram blocks in mixed content, wraps them in fenced code blocks, and renders via Mermaid.js CDN. Markdown files with ```mermaid fenced code blocks are also automatically detected and rendered as visual diagrams.
6. NFO files use automatic encoding detection: `DetectNfoEncoding()` analyzes content and selects CP437 (code page 437) for ASCII art or Windows-1251 (code page 1251) for Cyrillic text. On save, Cyrillic Unicode characters (U+0400-U+052F) trigger Windows-1251, otherwise CP437 is used.
7. All text operations work on any text-based file; Word files are treated as read-only sources (Quick Save/Auto-save will not overwrite .doc or .docx)
8. Binary file detection not implemented - editing and saving a binary file will corrupt it

### Toolbar Organization
Current toolbar button order (left to right):
1. Open (📁) - Open file dialog
2. Save As (💾+) - Save with new filename
3. Quick Save (💾) - Save current file
4. Font (A) - Font customization dialog
5. Hyperlink (🔗) - Add/edit hyperlinks
6. Preview Toggle (👁️/📝) - Raw/preview mode switching
7. PDF Export (📄) - Available when `DocumentModel.SupportsPreview()` is true or preview mode is active
8. A4 Resize (📐) - Resize the window to A4 portrait proportions

Right side (left to right): Status (including auto-save) | Theme Toggle (🌙/☀️) | Word Count

## Known Issues and Workarounds

### Build Warnings
- None in a full rebuild (checked with .NET SDK 9.0.101)
- **MSB3277**: Hidden with `NoWarn` in `ModernTextViewer.csproj`. The conflict comes from a WebView2 WPF assembly that the app doesn't use

### WebView2 Initialization
- First-time initialization takes about 2-3 seconds (older estimate, not re-measured)
- Timeout after 10 seconds triggers fallback to raw mode
- Memory usage increases by ~30-50MB when preview active (older estimate, not re-measured)

### Performance Considerations
- Large files (8000+ words) previously caused freezes - fixed in v1.0.1, according to its release notes
- Preview mode CSS cached after first generation
- Preview theme switching uses JavaScript instead of a page reload: about half a second or less, down from about 10 seconds (approximate times from development notes, not a benchmark)

## Testing Checklist

When making changes, verify:
1. Dark/light mode switching works in both raw and preview modes
2. Keyboard shortcuts function correctly with proper modifier keys
3. Auto-save runs every 5 minutes and saves when the document has a file path and is dirty (excluding .doc and .docx files)
4. Find/Replace works with case sensitivity and whole word options
5. Preview mode renders markdown correctly with tables, code blocks, lists
6. Preview mode renders HTML files by navigating WebView2 directly to the file URI
7. Preview mode renders Word files (.doc and .docx) by extracting plain text and displaying it via the Markdown-style preview
8. Mermaid diagrams (.mmd files and ```mermaid blocks in Markdown) are rendered visually using Mermaid.js with theme-aware rendering
9. PDF export button is enabled for Markdown/HTML/Word/Mermaid content and automatically switches to preview mode and opens print dialog
10. Window can be dragged by the title strip on the left and resized from all edges
11. Font dialog changes apply to the selected text, or to the whole editor if nothing is selected (they are not saved between sessions)
12. Web links open in the default browser when clicked