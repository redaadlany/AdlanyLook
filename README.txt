ADLANY'S LOOK - see what's inside a file with Space
====================================================

INSTALL
  Double-click INSTALL.bat. It builds the program on your PC (with the tools
  Windows already has, no internet needed), installs it and starts it.
  If Windows says "Windows protected your PC": More info > Run anyway.
  A lime "A" appears near the clock. It starts with Windows by itself.

USE
  • File Explorer or the Desktop: select a file, press SPACE.  Space or Esc
    closes it.
  • Anywhere else: right-click any file > "Preview with Adlany's Look"
    (Windows 11: right-click > Show more options). PSD, AI and PDF also get
    "Layers with Adlany's Look" / "Pictures inside".
  • Enter opens the file. Arrow keys go to the next / previous file
    (in Explorer, or in the preview window).
  • Pictures: wheel = zoom, drag = move, double-click = fit, Ctrl+1 = 100 %.
  • PDF and AI with several pages: Page Up / Page Down (or ‹ ›).
  • PSD / PSB: press L (or "Layers"). The design is on the left, every layer
    on the right (point at a layer to see where it is in the design).
      - click layers to pick them > "Extract selected" saves them as PNG
      - drag a layer straight into Photoshop, Illustrator, Canva or a folder
      - right-click a layer > Copy, then Ctrl+V anywhere
  • AI / PDF: press L (or "Pictures inside") to get the photos placed in the
    file, the same way. Shapes and text stay in Illustrator.
  • Also: right-click the "A" icon > "Layers of a PSD / pictures of an AI…".

THUMBNAILS IN FILE EXPLORER (new)
  After INSTALL.bat, these files show their picture in File Explorer instead
  of a white icon (View > Medium, Large or Extra large icons):
    AI, PSD, PSB, PDF, INDD, EPS, SVG / SVGZ, TGA
  • .ai: saved with "Create PDF Compatible File" (the default).
  • .indd and some .eps: the small picture InDesign / Illustrator keeps inside.
  • INSTALL.bat restarts File Explorer once (the taskbar blinks).
  • Still white icons? In File Explorer: View > Options > View, untick
    "Always show icons, never thumbnails".
  • Space, the preview window and L (layers) work exactly as before.

AUTOMATIC UPDATES (new)
  Adlany's Look checks GitHub (redaadlany/AdlanyLook) 1 minute after it
  starts and then every 6 hours. When there is a new version it downloads
  it and installs it by itself, then says "Adlany's Look is up to date".
  • Right-click the "A" near the clock > "Check for updates" to check now.
  • To publish an update: change the files on GitHub and raise the number
    in VERSION.txt (2 -> 3 -> 4...). Every PC gets it within 6 hours.

APP BADGES ON THUMBNAILS
  Every thumbnail shows the icon of the app that opens it in its corner,
  like the "Ai" on Illustrator files: Ps on PSD, Ai on AI/EPS, Id on INDD,
  Acrobat on PDF, and the app you chose for JPG, PNG, MP4, MP3, Word...
  • Changed the app that opens a type of file? Double-click BADGES.bat.
  • UNINSTALL.bat puts everything back as it was.

WHAT IT SHOWS
  Pictures: PNG, JPG, GIF (animated), BMP, TIFF, ICO, WebP / HEIC / RAW (when
            Windows has their codecs), SVG
  Design:   PSD, PSB (read directly, no Photoshop), AI and PDF (pages)
  Text:     TXT, MD, JSON, XML, CSV, code files…
  Media:    MP4, MOV, WEBM, MP3, M4A, WAV…
  ZIP:      the list of files inside
  Word, Excel, PowerPoint and others: with the same viewers as Explorer's
  preview pane (Office must be installed for Office files).
  Anything else: its icon, size and date.

NOTES
  • .ai files: Illustrator must have saved them with "Create PDF Compatible
    File" (the default).
  • Not working? Send build-log.txt (next to INSTALL.bat) or a screenshot.
  • To remove it: UNINSTALL.bat.
