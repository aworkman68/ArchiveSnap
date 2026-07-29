# ArchiveSnap

ArchiveSnap is a lightweight Windows desktop application designed to simplify repetitive screenshot capture workflows.

Instead of repeatedly opening the Snipping Tool, selecting the same region, and manually organizing screenshots, ArchiveSnap lets you define a capture region once and then save perfectly aligned images with a single key press.

Whether you're digitizing historical documents, collecting archival images, preparing files for OCR, or capturing technical documentation, ArchiveSnap removes the repetitive work so you can focus on your project.

---

## Features

- Fixed-region screenshot capture
- Automatic sequential file naming
- Continue numbering from existing files
- Multiple image formats
  - PNG
  - JPG
  - BMP
  - GIF
  - TIFF
- Configurable capture and end-session hotkeys
- Per-monitor DPI awareness
- Session status window
- Live next-filename preview
- Persistent user settings
- Lightweight Windows desktop application

---

## Typical Uses

ArchiveSnap was created for workflows involving repetitive image capture, including:

- National Archives research
- Historical document preservation
- OCR preparation
- Book digitization
- Newspaper digitization
- Auction catalog preservation
- Research collections
- Technical documentation
- Any repetitive screenshot workflow

---

## Why ArchiveSnap?

Windows Snipping Tool is excellent for occasional screenshots.

ArchiveSnap was built for situations where you need to capture hundreds—or even thousands—of images from the same region of the screen quickly and consistently.

By removing repeated region selection and manual file naming, ArchiveSnap dramatically speeds up large capture sessions while keeping images perfectly aligned.

---

## Roadmap

Planned features include:

- Thumbnail history
- Project profiles
- Session statistics
- OCR queue integration
- Contact sheet generation
- Automatic PDF creation
- Magnified region selector
- Undo last capture
- Capture verification
- Automatic updates

---

## Contributing

Contributions, feature requests, and bug reports are always welcome.

If you have an idea that could improve ArchiveSnap, please open an issue or submit a pull request.

---

## License

MIT License

---

## Acknowledgments

ArchiveSnap began as a utility to simplify large-scale archival screenshot workflows and continues to evolve through iterative development focused on usability, speed, and reliability.

## BUILD

1. Extract this entire folder.
2. Double-click Build.bat.
3. When the build completes, double-click ArchiveSnap.exe.

## WHAT'S NEW IN v1.3

- Renamed the application to ArchiveSnap.
- Corrected the Screenshot Session heading position so it is fully visible.
- The Screenshot Session window now grows to fit typical folder-path lengths.
- Very long paths wrap cleanly instead of being truncated.
- Widened the status-label column so Folder, Next, and Captured are not clipped.
- Improved status-window spacing, typography, and button alignment.
- Preserves all v1.2.2 features, including DPI-aware capture, sequential naming,
  remembered settings, and the live next-file preview.

## SETTINGS

For compatibility with earlier versions, the app stores its settings in:
%LOCALAPPDATA%\FixedRegionScreenshotCapture\settings.txt

## NOTES

- The selected region remains fixed until the session ends.
- Existing matching files are scanned so numbering continues automatically.
- Spacebar and Escape are the defaults. If Windows or another application has
  already reserved one of those keys, use function keys such as F8 and F9.
- JPEG quality is 90 percent.
