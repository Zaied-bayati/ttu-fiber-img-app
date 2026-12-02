# Fiber Img App: Quick Start

This is the short guide for taking a set of fiber images on a lab PC that is **already set up** (ZEN experiment, API token and stage settings are saved). For first-time setup or anything that goes wrong, see the [User Guide](USER_GUIDE.md).

**What the app does:** it moves the Thorlabs stage to evenly spaced positions, takes one picture with the Zeiss Axiocam at each one, lets you review the pictures, and saves them in a named folder (including `.bmp` files for AI training).

> **About the screenshots.** The pictures were taken with the app's simulators switched on (no hardware attached), so the live preview shows a test pattern. With the real camera you will see the camera image instead.

---

## Before you start (30-second checklist)

- [ ] **ZEN is open** and the Axiocam is connected to it. (The ZEN API Gateway starts automatically with ZEN.)
- [ ] In ZEN, **Unsupervised API Mode** is on (Tools → Options → ZEN API). It is normally left on.
- [ ] The **Thorlabs stage is powered on** and plugged in by USB.
- [ ] **Thorlabs XA / Kinesis software is closed.** It must not be running, or the app cannot reach the stage.
- [ ] Nothing is running in ZEN's own window (no live view, no acquisition).

---

## 1. Open the app

Press the Windows key, type **Fiber Img App**, and press Enter.

![Windows Start search showing Fiber Img App](images/01-start-menu.png)

The app opens on the **Capture** page. The app checks for updates when it starts.

![Capture page](images/02-capture-page.png)

The page has the live preview on the left. On the right are the **Camera**, **Stage** and **Sampling** controls. The stage position is shown at the top right (for example `NRT100: 12.5 mm`).

---

## 2. Check the camera and the stage are connected

The app connects the camera and the stage by itself when it opens. The text under the buttons says *"Stage and camera connected. Ready when you are."*

![Camera controls](images/03-camera-controls.png)

1. The status line under "Camera" should read `ZEN connected - experiment '…'`. If not, click **Connect camera**.

![Stage controls](images/04-stage-controls.png)

2. The status under "Stage" should say it is connected, and the stage position appears at the top right. If not, click **Connect stage**.
3. Click **Home stage** once after powering the stage on. The stage moves to its home position, so make sure nothing is in its way. You do not need to home again between samples: after every completed run the stage returns to the start on its own.

If either connection fails, a yellow message at the top of the page says why. See [Quick fixes](#quick-fixes) below. (Automatic connecting can be turned off in **Settings → Startup**.)

---

## 3. Check the image (optional)

Click **Start live**. The app repeatedly asks ZEN for a picture and shows each new one in the preview. Use it to check focus and framing.

- How often the picture refreshes depends on the **exposure time** set in the ZEN experiment. A long exposure means a slow refresh. A 10-second exposure gives about one new picture every 10+ seconds.
- **Double-click** the preview, or click **Fullscreen live**, for a larger zoomable view.
- Click **Stop live** when you are done. Begin Sampling also stops live view for you.

---

## 4. Take the images (Begin Sampling)

![Sampling controls](images/05-sampling-controls.png)

1. Under **Sampling**, enter **How many images?** (2 to 500). The app remembers the last number you used, even after a restart.
2. Read the line below it, for example *"Will take 10 images from 0 to 100 mm (about 11.111 mm apart)."* The start and end positions come from the travel limits saved in Settings. Images are spaced evenly from the first position to the last, including both ends.
3. Click **Begin Sampling**. For each position the app moves the stage, waits for it to arrive, and asks ZEN for one picture. The progress text under the buttons says which image it is on (for example *"Capturing image 2 of 10 at 11.111 mm…"*). When the last picture is taken, the stage drives back to the start (the minimum travel limit, normally 0 mm), ready for the next sample. You can review and save while it moves.
4. To stop early, click **Cancel**. Pictures already taken are kept so you can review and save them.

Two safety checks happen when you click **Begin Sampling**:

- **Unsaved pictures.** If the last run was not saved, the app asks first: **Save first**, **Discard and start**, or **Cancel**. A run is never thrown away by accident.
- **Disk space.** If the run will not fit on the disk, it does not start and a message says how much space is free and needed. A warning appears when space is getting low.

---

## 5. Review

When sampling finishes, a **Review images** section appears below the controls with one tile per picture. Each tile shows the image number and stage position (`#2 @ 11.111 mm`).

- **Double-click** a tile to open it fullscreen. Use the mouse wheel or the on-screen buttons to zoom.
- Click **Delete** on any tile you do not want. Deleted images are not saved.
- If a tile shows a gray placeholder with *"no preview (…)"*, ZEN took the picture but the app could not read it for display. The original `.czi` file is still saved. Tell whoever maintains the app and send them the Activity log text (see [Activity log](#activity-log)).

---

## 6. Save the session

1. Click **Save session to folder**.
2. A **Save session** box asks for two names:
   - **Session folder name**: the folder the images go in. It is pre-filled with the date and time (for example `2026-11-25_12-30-00`). Type your own, such as `Bale12`.
   - **Image name**: what each picture is called. Type, say, `beardA` and the pictures are saved as `beardA_1`, `beardA_2`, `beardA_3`, … in the order they were taken. Leave it blank to use the folder name. The box shows exactly what the files will be called.

   **Both boxes suggest the next name for you.** If the last sample was `beard_007`, the boxes already say `beard_008`, so for the usual next sample you only press **Save**. (A trailing number is counted up; a name without one is suggested unchanged.)

   Click **Save**, or **Cancel** to go back without saving.
   - Characters Windows does not allow in names (such as `\ / : * ? " < > |`) are replaced.
   - If the folder name already exists, a number is added (`_2`, `_3`, …). Nothing is overwritten.
   - If you deleted some pictures in review, the numbers still run 1, 2, 3, … with no gaps.
3. A message at the top shows where the folder was saved.

The default location is `Documents\TTU\FiberImgApp\Sessions`. The location is set under **Settings → Files → Sessions folder**.

**What is in the saved folder** (one set per kept image, named `<image name>_1`, `<image name>_2`, …):

| File | What it is |
| --- | --- |
| `.png` | Preview picture for quick viewing |
| `.czi` | The original, full-quality ZEN image |
| `.tif` | 16-bit TIFF of the image |
| `.bmp` | 8-bit grayscale BMP for AI training, scaled by the camera's bit depth so brightness is comparable between images |
| `session.json` | Stage positions, times and image sizes for the whole session |

To throw a session away instead, click **Discard session** and confirm. The unsaved pictures are deleted. **Save before you close the app:** reviewed images are only kept in the app until you save or discard them.

Saving *moves* the pictures out of ZEN's own image folder into your session folder, and discarding deletes them there, so ZEN's folder does not fill up over hundreds of samples.

---

## Activity log

The **Activity log** page (in the left menu) prints step-by-step status lines such as `[zen] ZEN connected…` and `[sample] Move to 11.111 mm (image 2/10)`. If something goes wrong, open this page, click **Copy all**, and paste the text into a message to whoever maintains the app.

![Activity log](images/10-activity-log.png)

---

## Quick fixes

| What you see | What to do |
| --- | --- |
| *"ZEN connect failed: gateway not reachable"* | ZEN is not running, or its API Gateway is not. Start ZEN, wait a moment, and click **Connect camera** again. |
| *"ZEN API control is locked (Unsupervised API Mode is off)"* | In ZEN: Tools → Options → ZEN API → turn on **Unsupervised API Mode**. Then click **Start live** again. |
| *"experiment already active"* or live view will not start | Something is running in ZEN's window. Stop it in ZEN, then try again. |
| Live preview is very slow to update | The exposure time in the ZEN experiment is long. Shorten it in ZEN. |
| *"Connect the stage first"* | Click **Connect stage**. Make sure the XA / Kinesis software is closed. |
| *"Connect the camera first"* | Click **Connect camera**. |
| The stage position shows `—` | The stage is not connected yet. |
| *"Could not connect automatically…"* | The app could not reach the stage or camera at start-up (it says which). Fix the cause, then click **Connect stage** / **Connect camera**. |
| *"Not enough disk space…"* | Free up space on the drive it names (for example, move old sessions elsewhere), or take fewer images. |
| *"Sampling is running…"* | A button that moves or reconnects hardware was pressed during a run. Wait for it to finish, or press **Cancel**. |

For anything else, see [Troubleshooting](USER_GUIDE.md#9-troubleshooting) in the User Guide.
