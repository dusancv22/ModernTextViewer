# PLANNING.md

## Project Overview

ModernTextViewer is a lightweight, modern Windows Forms text editor built with .NET 8.0. The application provides a clean, intuitive interface for viewing and editing various text-based file formats with features focused on developer and power-user productivity. The project aims to deliver a fast, responsive text editing experience with modern UI patterns while maintaining simplicity and performance.

### Key Goals
- Provide a modern, clean text editing interface
- Support multiple text file formats commonly used by developers and content creators
- Offer customizable viewing experience (themes, font sizes)
- Implement reliable auto-save functionality
- Maintain fast startup and responsive performance

### Key Differentiators
- Custom borderless window with modern styling
- Built-in dark/light mode toggle
- Intelligent auto-save with dirty state tracking
- Drag-and-drop file support
- Keyboard shortcuts for common editing actions
- Markdown, HTML, Word and Mermaid previews in WebView2, switched on with a button
- Theme switching in Markdown, Word and Mermaid previews without a page reload

## Technology Stack

### Frontend
- **Framework**: .NET 8.0 Windows Forms
- **Language**: C# 12.0
- **UI**: Windows Forms controls with custom styling
- **Window Management**: P/Invoke for custom window handling

### Backend
- **File Operations**: Async file I/O with UTF-8 encoding (CP437 or Windows-1251 for .nfo files)
- **Architecture**: Model-View-Service pattern
- **State Management**: DocumentModel for content and dirty state tracking
- **Markdown Processing**: Markdig v0.41.3 for HTML conversion
- **Legacy Word Files**: DocSharp.Binary.Doc v0.20.0 for reading .doc files
- **Web Rendering**: Microsoft.Web.WebView2 v1.0.3351.48 for modern HTML display

### Tools & Development
- **Build System**: .NET CLI / MSBuild
- **Target Platform**: Windows (.NET 8.0-windows)
- **Icon**: Custom application icon (icon.ico)

### Deployment
- **Platform**: Windows desktop application
- **Distribution**: Zip files on GitHub Releases (not every release has one)
- **Requirements**: .NET 8.0 Desktop Runtime, plus the WebView2 Runtime for preview and PDF export

## User Personas

### Primary User: Software Developer
- **Description**: Professional developers who work with various text files (code, config, documentation)
- **Needs**: 
  - Quick file editing without heavy IDE overhead
  - Support for common text formats (.txt, .md, .srt)
  - Dark mode for extended coding sessions
  - Reliable auto-save to prevent data loss
  - Keyboard shortcuts for efficiency
- **Pain Points**: 
  - Basic text editors can lack features such as Markdown and diagram previews
  - Heavy editors are overkill for simple text editing
  - Need consistent font sizing across editing sessions (not supported yet)
- **How ModernTextViewer Helps**: Provides modern UI, dark mode, auto-save, and keyboard shortcuts in a lightweight package

### Secondary User: Content Creator
- **Description**: Writers, bloggers, and content creators working with text-based content
- **Needs**:
  - Clean, distraction-free writing environment
  - Support for subtitle files (.srt) for video content
  - Markdown support for documentation and blogs
  - Adjustable font sizes for comfortable reading
- **Pain Points**:
  - Default text editors lack modern aesthetics
  - Need specialized tools for different text formats
  - Risk of losing work without proper auto-save
- **How ModernTextViewer Helps**: Unified interface for multiple text formats with auto-save and customizable display

### Tertiary User: System Administrator
- **Description**: IT professionals who frequently edit configuration files and logs
- **Needs**:
  - Quick file viewing and editing capabilities
  - Reliable handling of various text encodings
  - Minimal resource usage
  - Professional appearance for client-facing work
- **Pain Points**:
  - Need lightweight tools that don't consume system resources
  - Require consistent text encoding handling
- **How ModernTextViewer Helps**: Lightweight with proper UTF-8 encoding and professional modern interface

## Features

### Completed Features

#### Preview System
- **WebView2 Integration**: Modern web browser control for HTML rendering with lazy initialization
- **Preview on Demand**: Markdig converts Markdown to HTML when you switch to preview. The preview doesn't update while you type
- **Theme Synchronization**: Markdown, Word and Mermaid previews switch theme in place in about half a second or less, down from about 10 seconds with a page reload (approximate times from development notes, not a benchmark). HTML previews keep their own colors
  - **Technical Approach**: CSS custom properties + JavaScript injection instead of page reloads
  - **Performance Optimization**: Universal CSS with CSS variables for dynamic theme switching
  - **Fallback Mechanism**: Graceful degradation to page reload if JavaScript fails
  - **Visual Feedback**: CSS color transitions and status messages
- **Content Synchronization**: Edits carry over to Markdown, Word and Mermaid previews. HTML previews show the last saved file
- **File Format Support**: Preview available for .md, .markdown, .html, .htm, .doc, .docx and .mmd files. Mermaid diagrams need an internet connection
- **Error Handling**: If switching to preview fails, the app shows a message and returns to the raw text
- **Startup Timeout**: WebView2 initialization stops after 10 seconds
- **PDF Export**: Opens the browser print dialog from the toolbar, or with Ctrl+P in the editor

#### Core Text Editing
- **Multi-line Text Editor**: Full-featured text box with scrollbars and word wrapping
- **File Operations**: Open, Save, Save As with proper file dialogs
- **Auto-Save**: Timer-based auto-save every 5 minutes when content is modified, the document has a file path, and it isn't a Word file
- **Undo and Redo**: Ctrl+Z to undo, Ctrl+Y or Ctrl+Shift+Z to redo
- **Find and Replace**: Ctrl+F, with case-sensitive and whole-word options
- **Drag-and-Drop**: Direct file dropping onto the editor for quick opening

#### File Format Support
- **Text Files**: .txt, .log, .csv, .json, .xml, .ini, .config and .cs
- **Web and Diagram Files**: .html, .htm and .mmd
- **Word Files (.doc, .docx)**: Text only; Quick Save and auto-save never overwrite them
- **NFO Files (.nfo)**: CP437 or Windows-1251 encoding, detected automatically
- **Subtitle Files (.srt)**: Support for subtitle/caption files
- **Markdown Files (.md, .markdown)**: Editing and preview
- **UTF-8 Encoding**: Files are saved as UTF-8 without BOM, except .nfo files
- **Line Ending Normalization**: Converted to the system default on load and to Windows line endings (CRLF) on save

#### User Interface
- **Custom Borderless Window**: Custom title strip on the left edge
- **Dark/Light Mode Toggle**: Switchable color schemes. The choice isn't saved, so the app always starts in dark mode
- **Bottom Toolbar**: File, font, link, preview, PDF, A4 resize and theme buttons, plus status and word count
- **Window Controls**: Custom minimize, maximize and close buttons in the title strip
- **Responsive Design**: Proper window resizing and control anchoring

#### Font Management
- **Adjustable Font Size**: Zoom from 4pt to 96pt with Ctrl+Mouse Wheel
- **Default Font**: Consolas, 10pt
- **Font Dialog**: Font family, size, bold, italic and underline. These choices aren't saved between sessions
- **Keyboard Shortcuts**: Ctrl+B, Ctrl+I and Ctrl+U style the selected text on screen only, because files are saved as plain text

#### Window Management
- **Custom Window Dragging**: Drag the title strip on the left to move the window
- **P/Invoke Integration**: Native Windows API calls for smooth window operations
- **Minimize Functionality**: Custom minimize button with proper state management

#### Data Management
- **Document Model**: Centralized document state management
- **Dirty State Tracking**: Tracks changes for auto-save. The unsaved-changes warning doesn't rely on it: it compares the text and links with the last opened or saved version
- **File Path Management**: Proper file path handling and display
- **Content Synchronization**: Real-time synchronization between UI and model

#### Text Enhancement Features
- **Hyperlink Support**: Rich text hyperlink functionality with visual styling and interaction
  - Add hyperlinks via right-click context menu "Add Hyperlink...", toolbar button (🔗), or Ctrl+K shortcut
  - Visual styling with blue text and underline in light mode, light blue (#4DA6FF) in dark mode
  - Click to open web links in the default browser
  - Edit existing hyperlinks and remove hyperlinks via dialog
- **Clipboard Integration**: Advanced clipboard support with format preservation
  - Plain text, RTF, and HTML format support
  - The right-click Copy command includes links as RTF and HTML, for apps that accept those formats
- **File Persistence**: Hyperlink metadata storage in text files
  - Hyperlinks saved as JSON in a comment at the end of the file (except in .nfo files)
  - The comment is hidden in ModernTextViewer but visible in other text editors
  - Hyperlinks automatically loaded when reopening files
- **Position Tracking**: Dynamic hyperlink position management during text editing
- **Custom Styled Dialog**: Hyperlink dialog matching application theme (dark/light mode)

### In-Progress Features
- No features currently in active development

### Planned Features

#### Enhanced Text Editing
- **Line Numbers**: Optional line number display in gutter
- **Word Wrap Toggle**: User-configurable word wrapping
- **Tab Size Configuration**: Adjustable tab width for different file types
- **Syntax Highlighting**: Basic syntax highlighting for common formats
- **Advanced Hyperlink Features**: Enhanced hyperlink functionality
  - Bulk hyperlink operations (add/edit/remove multiple links)
  - Hyperlink validation and broken link detection
  - Export hyperlinks to external formats

#### File Operations
- **Recent Files Menu**: Quick access to recently opened files
- **File Type Association**: Register as default handler for supported formats
- **Multiple File Support**: Tab-based interface for multiple open files
- **File Comparison**: Side-by-side diff view for file comparison
- **Backup Creation**: Automatic backup file generation

#### User Experience
- **Settings Panel**: Centralized configuration interface
- **Custom Themes**: Additional color schemes beyond dark/light
- **Window State Persistence**: Remember window size and position
- **More Status Information**: Cursor position and more statistics (status messages and word count already exist)

#### Performance Optimization
- **Large File Handling**: Further improvements (files of 1 MB or more are already read in chunks)
- **Memory Management**: Improved memory usage for large documents
- **More Lazy Loading**: Load more parts on demand (WebView2 and the right-click menu already do this)

## Architecture

### System Architecture
ModernTextViewer follows a **Model-View-Service** pattern that separates concerns and maintains clean code organization:

```
┌─────────────────┐    ┌──────────────────┐    ┌─────────────────┐
│   Presentation  │    │    Business      │    │     Data        │
│     Layer       │    │     Logic        │    │   Services      │
├─────────────────┤    ├──────────────────┤    ├─────────────────┤
│ MainForm        │◄──►│ DocumentModel    │◄──►│ FileService     │
│ Dialogs         │    │                  │    │                 │
│ UI Controls     │    │ State Management │    │ File I/O        │
└─────────────────┘    └──────────────────┘    └─────────────────┘
```

### Component Structure

#### Entry Point
- **Program.cs**: Application initialization and Windows Forms configuration

#### View Layer (Forms & Controls)
- **MainForm.cs**: Primary application window handling all UI interactions, events, and user input coordination
- **CustomToolbar.cs**: Empty placeholder class. MainForm creates the toolbar

#### Model Layer
- **DocumentModel.cs**: Central document state management including content, file path, and dirty state tracking

#### Service Layer
- **FileService.cs**: Asynchronous file operations with proper encoding, error handling, and line ending normalization
- **PreviewService.cs**: Creates the HTML for Markdown, Word and Mermaid previews
- **DocxPreviewService.cs and DocPreviewService.cs**: Extract text from Word files
- **HyperlinkService.cs**: Link metadata in saved files and link clipboard formats

### Data Flow
1. **User Input** → MainForm captures events
2. **Business Logic** → DocumentModel updates state
3. **Data Persistence** → FileService handles file operations
4. **UI Updates** → MainForm reflects state changes

### Key Design Patterns
- **Observer Pattern**: Event-driven communication between components
- **Service Layer**: Separation of file operations from UI logic
- **State Management**: Centralized document state in DocumentModel
- **Async/Await**: Non-blocking file operations

## UI/UX Patterns

### Visual Design
- **Flat Design**: Minimal interface; the hyperlink dialog has a drop shadow
- **Color Consistency**: Coordinated color schemes across all UI elements
- **Custom Window Chrome**: Borderless window with integrated controls
- **Responsive Layout**: Proper scaling and anchoring for different window sizes

### Interaction Patterns
- **Keyboard Shortcuts**: Available for common editing actions, but not for Open, Save As, preview, theme, the font dialog or A4 resize
- **Drag-and-Drop Support**: Intuitive file opening through drag-and-drop
- **Hover Feedback**: Visual feedback for interactive elements
- **Context-Aware Actions**: Smart defaults based on current state

### Accessibility
- **High Contrast**: No specific support; most colors are set in the code
- **Keyboard Navigation**: Not every toolbar action has a keyboard shortcut
- **Tab Order**: No custom tab order is set

## Business Rules

### File Handling
- Only one file can be open at a time (current limitation)
- Supported formats: .txt, .log, .csv, .json, .xml, .ini, .config, .cs, .srt, .nfo, .md, .markdown, .html, .htm, .mmd, and text from .doc and .docx. The Open dialog can also show all files (*.*), but the app doesn't detect binary files, and editing and saving one will corrupt it
- UTF-8 encoding without BOM when saving, except .nfo files (CP437 or Windows-1251)
- Line endings normalized to system default on load and to CRLF on save
- Auto-save only saves when content is modified, a file path exists, and the file isn't a Word file

### User Experience
- Zoom is limited to a font size of 4-96pt
- The app always starts in dark mode
- Closing the app, or opening or dropping in another file, asks whether to save unsaved changes (Save, Don't Save or Cancel)
- Auto-save interval is fixed at 5 minutes
- Window dragging only works from the title strip on the left

### Data Integrity
- All file operations use async patterns to prevent UI blocking
- Dirty state is used for auto-save. Opening a file that has line breaks marks it as changed, so auto-save rewrites the file after 5 minutes even if nothing was edited (known gap)
- Error handling with user-friendly error messages
- The app doesn't create missing folders when saving

## Integration Points

### Windows API
- **P/Invoke Calls**: Custom window management through user32.dll
- **File System**: Standard .NET file I/O operations
- **Clipboard**: Advanced clipboard integration for cut/copy/paste with rich text format support (plain text, RTF, HTML)

### .NET Framework
- **Windows Forms**: Primary UI framework
- **System.IO**: File operations and path management
- **System.Text**: Encoding and text processing
- **System.Drawing**: Font and color management

### Future Integration Opportunities
- **Windows Shell**: File type association and context menu integration
- **Cloud Storage**: OneDrive, Google Drive integration
- **Version Control**: Git integration for tracked files
- **External Tools**: Integration with external diff tools

## Performance Considerations

### Current Optimizations
- **Async File I/O**: Non-blocking file operations
- **Timer-Based Auto-Save**: Efficient periodic saving
- **UTF-8 Encoding**: Used to save files, except .nfo files
- **Event-Driven Architecture**: Minimal polling, maximum responsiveness
- **Optimized Rendering**: Flicker-free hyperlink rendering with efficient redraw management
- **Position Tracking**: Efficient hyperlink position updates during text modifications
- **In-Place Preview Theme Switching**: About half a second or less, down from about 10 seconds (approximate times from development notes, not a benchmark)
  - **CSS Custom Properties**: Theme variables for changing colors in place
  - **JavaScript Injection**: ExecuteScriptAsync() for direct DOM manipulation
  - **Cached CSS**: Pre-generated universal CSS with smooth transitions
  - **Fallback**: Reloads the page if the script fails or takes more than 2 seconds
- **WebView2 Optimization**: Lazy initialization and resource-efficient HTML generation

### Identified Performance Areas
- **Large File Handling**: Files > 10MB may cause UI responsiveness issues
- **Memory Usage**: Entire file content loaded into memory
- **Startup Time**: More parts could load on demand (WebView2 and the right-click menu already do)
- **Font Rendering**: Room for improvement with custom text rendering
- **WebView2 First Load**: Initial preview activation takes about 2-3 seconds each time the app is opened (older estimate, not re-measured)
- **Memory Usage in Preview**: WebView2 adds about 30-50MB (older estimate, not re-measured)

### Future Optimizations
- **Virtual Text Rendering**: For very large files
- **Incremental Display**: Show large files while they load (files of 1 MB or more are already read in chunks)
- **Memory Pooling**: Reuse memory allocations
- **Background Processing**: Move heavy operations to background threads

## Security Measures

### Current Security Features
- **File Check**: Confirms that a file exists before opening it
- **Exception Handling**: Errors when opening, saving, previewing or exporting a file are caught and shown to the user
- **Preview Settings**: The preview's right-click menu, developer tools, general autofill and password saving are turned off

### Security Considerations
- **File Access**: No restrictions on file system access (by design for text editor)
- **Memory Safety**: Relies on .NET garbage collection
- **Script Execution**: The app has no macros, but HTML and Markdown previews can run scripts inside a file. Don't preview files you don't trust
- **No Content Sanitization**: Markdown previews allow raw HTML, and Mermaid uses its `loose` security level
- **Link Safety**: The link dialog requires an address but doesn't check whether it's safe. Addresses containing `://` are passed to Windows unchanged, which may open something other than a browser. Don't click links in files you don't trust
- **Link Metadata**: Stored as plain-text JSON. Link addresses aren't checked when a file is opened

### Future Security Enhancements
- **File Size Limits**: Configurable maximum file size
- **File Type Validation**: Enhanced file type checking
- **Secure File Handling**: Additional validation for untrusted files

## Development Guidelines

### Coding Standards
- **C# Conventions**: Follow Microsoft C# coding conventions
- **Async/Await**: Use async patterns for I/O operations
- **Exception Handling**: Comprehensive error handling with user feedback
- **Event-Driven Design**: Use events for component communication

### Architecture Principles
- **Separation of Concerns**: Clear separation between UI, business logic, and services
- **Single Responsibility**: Aim for one purpose per class (MainForm currently handles many)
- **Dependency Injection**: Not currently used; the app calls static service methods
- **SOLID Principles**: Follow SOLID design principles where applicable

### Testing Strategy
- **Manual Testing**: Current testing approach through user scenarios
- **Unit Testing**: Future implementation of automated unit tests
- **Integration Testing**: Future tests for file operations and UI interactions
- **Performance Testing**: Future tests with large files and extended usage

### Code Quality
- **Nullable Reference Types**: Enabled for better null safety
- **Implicit Usings**: Enabled for cleaner code
- **Code Analysis**: Built-in .NET analyzers
- **Documentation**: XML comments on some classes and methods

## Technical Debt and Improvements

### Current Technical Debt
- **Auto-Save Rewrites Unedited Files**: Opening a file that has line breaks marks it as changed, so auto-save saves it again (as UTF-8 with CRLF line endings) after 5 minutes
- **No Automated Testing**: Lack of unit tests and integration tests
- **Single File Limitation**: Cannot open multiple files simultaneously
- **Hardcoded Values**: Some configuration values are hardcoded
- **Limited Error Recovery**: Could improve error handling and recovery
- **No Logging**: Missing logging infrastructure for debugging

### Refactoring Opportunities
- **Configuration Management**: Implement proper settings management
- **Theme System**: Refactor color management into theme system
- **Plugin Architecture**: Design extensible plugin system
- **Localization**: Prepare for multi-language support
- **Resource Management**: Better disposal of resources

### Documentation Needs
- **API Documentation**: XML documentation for all public methods
- **User Manual**: Comprehensive user guide
- **Developer Guide**: Setup and contribution guidelines
- **Architecture Documentation**: Detailed technical documentation

### Testing Strategy Implementation
- **Unit Test Framework**: Set up MSTest or xUnit framework
- **Mock Framework**: Implement Moq for service testing
- **UI Testing**: Consider automated UI testing framework
- **Performance Benchmarks**: Establish performance baselines

## Development Roadmap

### Short-Term Goals (Next 3 months)
1. **Enhanced Text Features**
   - Add line numbers option
   - Implement word wrap toggle

2. **User Experience Improvements**
   - Add recent files menu
   - Implement settings persistence
   - Show more status information, such as cursor position

3. **Technical Improvements**
   - Add comprehensive unit tests
   - Implement proper logging system
   - Optimize large file handling

### Medium-Term Goals (3-6 months)
1. **Advanced Features**
   - Multi-tab support for multiple files
   - Basic syntax highlighting
   - File comparison functionality

2. **Performance Optimization**
   - Implement virtual text rendering
   - Add memory usage optimization
   - Improve startup performance

3. **Integration Features**
   - Windows file type association
   - Cloud storage integration
   - External tool integration

### Long-Term Vision (6+ months)
1. **Platform Expansion**
   - Consider cross-platform support
   - Evaluate modern UI frameworks
   - Mobile companion app

2. **Advanced Functionality**
   - Plugin architecture
   - Macro recording and playback
   - Advanced text processing features

3. **Enterprise Features**
   - Team collaboration features
   - Version control integration
   - Enterprise deployment options

## Priority Matrix

### High Priority
- Unit testing implementation
- Recent files menu
- Settings persistence
- Large file optimization

### Medium Priority
- Multi-tab support
- Line numbers display
- More status information
- Basic syntax highlighting
- Performance profiling

### Low Priority
- Plugin architecture
- Advanced themes
- Cloud integration
- Mobile companion
- Localization support

---

*Last Updated: 2026-12-02*
*Document Version: 1.3*

**Recent Major Updates:**
- Corrected descriptions of current features, limits and security to match the code (the roadmap timeframes are from 2025)
- Added Markdown preview with WebView2
- Added in-place preview theme switching using CSS custom properties and JavaScript injection
- Added PreviewService and WebView2 to the architecture documentation