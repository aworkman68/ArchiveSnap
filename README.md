# ArchiveSnap
ArchiveSnap is a lightweight Windows application for rapidly capturing fixed-region screenshots with automatic sequential file naming, designed for digitization, archival research, OCR workflows, and other high-volume image capture tasks.

BUILD
-----
1. Extract this entire folder.
2. Double-click Build.bat.
3. When the build completes, double-click ArchiveSnap.exe.

WHAT'S NEW IN v1.3
------------------
- Renamed the application to ArchiveSnap.
- Corrected the Screenshot Session heading position so it is fully visible.
- The Screenshot Session window now grows to fit typical folder-path lengths.
- Very long paths wrap cleanly instead of being truncated.
- Widened the status-label column so Folder, Next, and Captured are not clipped.
- Improved status-window spacing, typography, and button alignment.
- Preserves all v1.2.2 features, including DPI-aware capture, sequential naming,
  remembered settings, and the live next-file preview.

SETTINGS
--------
For compatibility with earlier versions, the app stores its settings in:
%LOCALAPPDATA%\FixedRegionScreenshotCapture\settings.txt

NOTES
-----
- The selected region remains fixed until the session ends.
- Existing matching files are scanned so numbering continues automatically.
- Spacebar and Escape are the defaults. If Windows or another application has
  already reserved one of those keys, use function keys such as F8 and F9.
- JPEG quality is 90 percent.

ROADMAP
-------
The planned next version will begin the GitHub/Visual Studio Code phase and
introduce a recent-capture thumbnail strip.
