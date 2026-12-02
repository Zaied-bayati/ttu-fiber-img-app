# Fiber Img App: User Guide

The detailed guide: how the pieces fit together, how to set up a PC from scratch, what every setting does, how to use each part of the app, and what to do when something goes wrong. If the lab PC is already set up and you only need the steps for taking images, use the [Quick Start](QUICK_START.md).

> **About the screenshots.** The pictures were taken with both simulators switched on (no hardware attached), so the live preview shows a test pattern. With the real camera and stage you will see the camera image and real positions.

**Contents**

1. [What the app does](#1-what-the-app-does)
2. [What you need](#2-what-you-need)
3. [Installing and updating the app](#3-installing-and-updating-the-app)
4. [Setting up the Thorlabs stage](#4-setting-up-the-thorlabs-stage)
5. [Setting up Zeiss ZEN and the Axiocam](#5-setting-up-zeiss-zen-and-the-axiocam)
6. [Settings reference](#6-settings-reference)
7. [Using the app](#7-using-the-app)
8. [The Activity log](#8-the-activity-log)
9. [Troubleshooting](#9-troubleshooting)
10. [Glossary](#10-glossary)

---

## 1. What the app does

Fiber Img App automates taking a series of microscope pictures along a fiber. You choose how many pictures you want. The app moves a **Thorlabs NRT100 stage** (driven by a **BSC202 controller**) to evenly spaced positions between a minimum and a maximum, and at each one asks the **Zeiss ZEN** software to take a picture with the **Axiocam 820 mono** camera. You review the pictures, delete any you do not want, and save the rest into a named folder.

The app does **not** talk to the camera directly. ZEN owns the camera. The app asks ZEN to take pictures through the **ZEN API Gateway**, then reads the image file ZEN writes.

```text
  Fiber Img App ----(ZEN API)----> ZEN API Gateway ----> ZEN software ----> Axiocam 820 mono
        ^                                                     |
        |                                                     v
        +-------- reads the .czi image file <----------- ZEN image folder

  Fiber Img App ----(Thorlabs XA SDK, USB)----> BSC202 controller ----> NRT100 stage
```

---

## 2. What you need

| Item | Notes |
| --- | --- |
| Windows 11 PC | The same PC that runs ZEN and has the stage's USB cable |
| **Zeiss ZEN** (ZEN blue or ZEN core) | Version **3.11 or newer** |
| **ZEN API Gateway** | Installed with the ZEISS Microscopy Installer (ZMI) |
| **Axiocam 820 mono** | Connected to ZEN, with a saved ZEN experiment that uses it |
| **Thorlabs XA** software | Installs the USB drivers and the SDK the app uses |
| **NRT100 stage + BSC202 controller** | Powered on and connected by USB |
| Internet access to GitHub | Only for installing and updating the app |

---

## 3. Installing and updating the app

The app is delivered as a Windows package that updates itself from GitHub. This is done once per PC.

**Step 1: Trust the app's certificate (once per PC).** The package is signed with a lab certificate, `FiberImgApp.cer`. Windows must trust it before it will install the app.

1. Get `FiberImgApp.cer` from whoever maintains the app.
2. Double-click it → **Install Certificate** → **Local Machine** → **Place all certificates in the following store** → **Trusted People**. (Run as administrator.)
3. If the install still complains that the publisher is not trusted, install the same certificate into **Trusted Root Certification Authorities** as well. Do this on lab machines only.

**Step 2: Allow app installs.** In Windows 11: Settings → System → For developers (or Apps) and allow installing apps from outside the Store, if your edition requires it.

**Step 3: Install.** Open this address in a browser and follow the App Installer window:

`https://github.com/Zaied-bayati/ttu-fiber-img-app/releases/latest/download/FiberImgApp.appinstaller`

Use the `.appinstaller` link, not a downloaded `.msix` file. The `.appinstaller` is what makes automatic updates work.

**Step 4: Start it.** Press the Windows key, type **Fiber Img App**, and press Enter.

![Windows Start search showing Fiber Img App](images/01-start-menu.png)

**Updates.** Each time a new version is released, the app picks it up the next time you start it. If no update is offered, the app was probably installed from a loose `.msix` file; reinstall from the `.appinstaller` link above.

> Developers building the app from source should read [SETUP.md](SETUP.md) instead.

---

## 4. Setting up the Thorlabs stage

1. Install **Thorlabs XA** from Thorlabs' Motion Control downloads. It installs the USB drivers and the SDK.
2. Connect the BSC202 controller to the PC by USB and power it on.
3. **Close the XA and Kinesis programs.** The stage can only be used by one program at a time, so if they are open the app cannot connect.
4. In the app, open **Settings** and scroll to **Thorlabs stage**. Turn **off** *Use Thorlabs simulator (no hardware)* (see the switch in the screenshot below), set the options, and click **Save settings**.

![Thorlabs stage settings and travel limits](images/07-settings-thorlabs-travel.png)

| Setting | What to set |
| --- | --- |
| **Use Thorlabs simulator** | **Off** for the real stage. On pretends to have a stage, for testing without hardware. |
| **Serial number (optional)** | Leave blank if only one controller is connected. Otherwise enter the controller's serial number. |
| **BSC202 channel** | The channel the NRT100 is plugged into. Normally **1**. |

Just below, **Travel limits** set how far the stage moves. Scroll down for the speed and the manual controls:

![Motion profile and manual move](images/08-settings-motion-manual.png)

| Setting | What it does |
| --- | --- |
| **Minimum / Maximum (mm)** | The first and last positions of a sampling run (the **Travel limits** in the screenshot above). The NRT100 travels about 0 to 100 mm, and a run in the screenshot covers 0 to 100 mm. |
| **Velocity (mm/s)** | How fast the stage moves between positions (5 in the screenshot). |
| **Acceleration (mm/s²)** | How quickly it speeds up and slows down (10 in the screenshot). |
| **Jog step (mm)** | How far one press of **Jog −** or **Jog +** moves the stage. |

Use the **Jog −**, **Jog +**, **Home** and **Stop** buttons, and **Go to position** with the **Go to** button, to move the stage by hand and check it works before running a sampling. **Stop** halts any movement.

---

## 5. Setting up Zeiss ZEN and the Axiocam

### 5.1 Install ZEN and the ZEN API Gateway

1. Install ZEN (version 3.11 or newer) with the Axiocam 820 mono working in it.
2. Install the **ZEN API Gateway** with the ZEISS Microscopy Installer (ZMI). The Gateway starts automatically whenever ZEN starts. Its icon appears in the Windows system tray; hover over it to see the port it uses and which programs are connected.

### 5.2 Turn on Unsupervised API Mode

The app starts pictures from outside ZEN, which ZEN only allows when this mode is on.

- **ZEN blue:** Tools → Options → ZEN API → tick **Enable Unsupervised API Mode**.
- **ZEN core:** Maintenance → General Options → ZEN API → tick **Enable Unsupervised API Mode**.

### 5.3 Create the ZEN experiment

1. In ZEN, create an experiment that uses the **Axiocam 820 mono** as its active camera.
2. Set the exposure, light source and any other imaging settings you want for every picture.
3. Save it, and note its name **without** the `.czexp` ending (for example `FiberImaging`).

A simple one-picture experiment is all that is needed. The app takes one picture each time it asks. **The exposure time sets how fast live view refreshes.** A long exposure means a slow refresh, so keep it as short as the image allows.

### 5.4 Find the connection details

| Detail | Where to find it |
| --- | --- |
| **Port** | Hover over the ZEN API Gateway tray icon. The default is **5002**. If the saved port does not answer, the app also tries 5002, 50051 and 5000. |
| **Control token** | The Gateway tray icon's menu can copy it, or read `C:\ProgramData\Carl Zeiss\ZEN APIGateway\GlobalControlToken.txt`. **Keep it private.** If you leave the token blank in the app, it reads this file itself. |
| **Certificate** | Found automatically in `C:\ProgramData\Carl Zeiss\ZEN APIGateway\Certificates\`. Normally nothing to do. |

### 5.5 Enter the details in the app

Open **Settings → Zeiss ZEN / Axiocam**.

![Zeiss ZEN settings](images/06-settings-zen.png)

1. Turn **off** *Use ZEN simulator (no Gateway)*. (In the screenshot it is still on.)
2. **Gateway host:** `localhost` (ZEN and the app run on the same PC).
3. **Gateway port:** the port from the tray icon (usually 5002).
4. **Experiment name (no .czexp):** the name from step 5.3.
5. **API control token:** paste it, or leave blank to use the token file.

![Experiment name, token, certificate and Connect buttons](images/06b-settings-zen-connect.png)

6. Leave **Gateway certificate path** blank and **Allow untrusted certificate** off unless you were told otherwise.
7. Scroll to the bottom and click **Save settings**. Changes take effect straight away: no restart is needed. If the camera was connected, it reconnects with the new details, and the message at the top of Settings says what changed.

![Files and Save settings](images/09-settings-files-save.png)

Finally, press **Connect camera** (here in Settings, or on the Capture page). The status should read `ZEN connected - experiment '<your experiment>' (localhost, port 5002, …)`.

---

## 6. Settings reference

Open **Settings** from the left menu. Change what you need, then click **Save settings** at the bottom. Every change applies immediately, without restarting the app:

- Switching a simulator on or off swaps to the other camera or stage. If it was connected, the new one is connected for you. If live view was running, it stops and you press **Start live** again.
- Changing the ZEN host, port, experiment, token or certificate reconnects a connected camera.
- Changing the stage serial number or channel reconnects a connected stage.
- Travel limits, speed and the sessions folder are used from the next move or save.

**During a sampling run** the camera and stage buttons in Settings are locked, and a banner says so (**Stop** still works). You can still change settings and click **Save settings**: they are saved at once and applied to the hardware automatically as soon as the run ends, and the Capture page then shows *"Settings saved during the run have been applied."*

| Setting | Meaning |
| --- | --- |
| **Use ZEN simulator** | On: fake camera, no ZEN needed (for testing the app). Off: real ZEN. Takes effect when you click **Save settings**. |
| **Gateway host / port** | Where the ZEN API Gateway listens. `localhost` and usually 5002. |
| **Stream all channels** | Leave **on**. Only affects the *Detect stream channel* diagnostic. |
| **Pixel stream channel** | Only used when *Stream all channels* is off. Leave alone. |
| **Experiment name** | The saved ZEN experiment to run, without `.czexp`. |
| **API control token** | The Gateway's token. Blank means read it from the token file. |
| **Gateway certificate path** | Optional. Only for a non-standard certificate. |
| **Allow untrusted certificate** | Lab-only escape hatch for certificate errors. Leave **off** normally. |
| **Connect camera / Disconnect camera** | Open or close the link to ZEN. |
| **Detect stream channel** | A diagnostic for support. It starts the experiment, listens for about 20 seconds, and reports whether ZEN sends live pixel data. Live view and previews do **not** depend on it. |
| **Use Thorlabs simulator** | On: fake stage. Off: the real stage. |
| **Serial number** | Optional controller serial number. |
| **BSC202 channel** | Controller channel the NRT100 is on (normally 1). |
| **Connect stage / Disconnect stage** | Open or close the link to the stage. |
| **Travel limits: Minimum, Maximum (mm)** | First and last positions of a sampling run. |
| **Motion profile: Velocity, Acceleration** | Speed of stage moves. |
| **Manual move: Jog step, Jog −/+, Home, Stop, Go to position** | Move the stage by hand. |
| **Startup: Connect the camera and stage when the app starts** | On (default): the app connects both by itself when it opens. Turn off on a PC without the hardware. |
| **Sessions folder** | Where saved sessions go. The default is `Documents\TTU\FiberImgApp\Sessions`. |

---

## 7. Using the app

### 7.1 The Capture page

![Capture page](images/02-capture-page.png)

| Area | What it is |
| --- | --- |
| **Live preview** (left) | Shows the camera image during live view, or "Connect camera and start live" before that. Double-click it for a zoomable fullscreen view. |
| **Stage position** (top right) | The stage position, for example `NRT100: 12.5 mm`, or `—` if not connected. |
| **Warning bar** (top) | A yellow bar appears when something needs attention. Click the × to dismiss it. |
| **Camera, Stage, Sampling** (right) | The controls described below. |

### 7.2 Camera and live view

![Camera controls](images/03-camera-controls.png)

- **Connect camera:** opens the link to ZEN. The line above the buttons shows the status. The app normally connects by itself when it opens (Settings → Startup), so this is only needed if that failed.
- **Start live:** shows a continuously updating picture. The app asks ZEN for a picture, and as soon as ZEN has written the image file it asks for the next one, while a second part of the app reads each finished file, shows it, and deletes it. The status line then reads `ZEN live running (snap -> read CZI)` with the current rate in frames per second. A few seconds in, the Activity log also prints a line such as `Live view rate: 1.8 frames/s (…)`.
- **Stop live:** stops live view and removes the temporary image files it made.
- **Fullscreen live:** opens the live image in a large window.

**Why the refresh can be slow.** Every live picture is a real ZEN picture, so the refresh rate is limited by ZEN's exposure time plus a little overhead. At a 10-second exposure, live view cannot refresh faster than once every 10 seconds. Lower the exposure in the ZEN experiment to speed it up.

### 7.3 Stage

![Stage controls](images/04-stage-controls.png)

- **Connect stage:** opens the link to the stage. The status line shows whether the Thorlabs SDK was found and whether the stage is connected. Like the camera, the stage is connected automatically when the app opens.
- **Home stage:** drives the stage to its home position. Do this after powering on, and keep the stage clear. There is no need to home between samples; see 7.4.

For fine control (jogging and going to a position), use the Manual move section in **Settings**.

### 7.4 Sampling

![Sampling controls](images/05-sampling-controls.png)

1. **How many images?** Enter 2 to 500. The last number used is remembered, even after a restart.
2. The summary line shows the plan: *"Will take 10 images from 0 to 100 mm (about 11.111 mm apart)."* Positions run from the minimum to the maximum travel limit and are evenly spaced, with the first image at the minimum and the last at the maximum. The spacing is (maximum − minimum) ÷ (images − 1). To change the range, change the travel limits in Settings.
3. **Begin Sampling** needs both the stage and the camera connected. It tells you if one is missing. Before starting it also checks:
   - **Unsaved pictures:** if the last run was not saved, it asks **Save first**, **Discard and start**, or **Cancel**.
   - **Disk space:** each picture is written once into ZEN's image folder and again into the session folder (roughly 100+ MB per picture in total, measured from your real runs). If the run will not fit, it does not start; if space is getting low, a warning appears.

   Then it applies your velocity and acceleration, then for each position it moves the stage, waits for it to arrive, and asks ZEN for one picture. Live view is stopped automatically.
4. **Back to the start.** When a run completes, the stage drives back to the start of the travel range (the **Minimum** travel limit, normally 0 mm) so the next sample can begin straight away. The review images appear at once, and you can save while the stage moves. **Begin Sampling** is unavailable until the stage is back. **Cancel** stops the return. A cancelled or failed run does not move the stage back, so you can see where it stopped.
5. The text under the buttons shows progress, for example *"Capturing image 2 of 10 at 11.111 mm…"*.
6. **Cancel** stops the run. Anything already captured stays available for review and saving.

If something goes wrong part-way through (for example the camera stops responding), the images already taken are kept and shown for review, with a message explaining what happened.

### 7.5 Reviewing the images

When a run ends, **Review images** shows one tile per picture, labelled with its number and position (for example `#2 @ 11.111 mm`).

- **Double-click** a tile to open it fullscreen. Zoom with the mouse wheel or the on-screen buttons.
- **Delete** removes that image from the session. It will not be saved.
- A tile with a gray square and *"no preview (…)"* means ZEN took the picture and its `.czi` file is safe, but the app could not read it to draw a preview. The reason is written on the tile. Copy the [Activity log](#8-the-activity-log) and send it to the person who maintains the app.

> Preview pictures are brightness-stretched so they are easy to see. The `.czi`, `.tif` and `.bmp` files keep consistent brightness (see below).

### 7.6 Saving a session

1. Click **Save session to folder**.
2. The **Save session** box asks for:
   - **Session folder name**: suggested from the last name you saved (see below); the first time, the date and time. A blank name uses the date and time.
   - **Image name**: the base name for the pictures. With `beardA`, the files are `beardA_1`, `beardA_2`, `beardA_3`, … in capture order. Leave it blank to use the folder name. The line under the boxes shows exactly what the files will be called.
   - **Suggested names:** both boxes are pre-filled with the next name after the last one you saved. A trailing number is counted up and keeps its zeros (`beard_007` → `beard_008`, `S9` → `S10`); a name without a number is suggested unchanged. For a routine next sample, just press **Save**. The names are remembered after a restart.

   Click **Save**, or **Cancel** to leave without saving.
   - Characters Windows does not allow in names are replaced.
   - A folder name that already exists gets a number added (`_2`, `_3`, …); existing folders are never overwritten.
   - Numbers have no gaps: if you deleted pictures in review, the kept ones are still numbered 1, 2, 3, …
3. A message at the top confirms the folder path.

Click **Discard session** to throw the images away; you are asked to confirm, and the unsaved pictures are deleted. Reviewed images live only in the app until saved or discarded, so **save before closing the app.**

**ZEN's image folder is kept clean.** While sampling, ZEN writes each picture into its own image folder. When you save, the app *moves* those files into the session folder; when you discard (or delete a picture in review and then save), it deletes them. Only files the app created are touched (ZEN's pictures for this app are named `Capture_…`). Without this, hundreds of samples would slowly fill the disk.

**What is saved.** Inside the session folder, each kept image gets a set of files named `<image name>_<number>`, for example `beardA_1.png`, `beardA_1.czi`, `beardA_1.tif`, `beardA_1.bmp`:

| File | Contents |
| --- | --- |
| `.png` | Preview picture, brightness-stretched for viewing |
| `.czi` | The original ZEN image, full quality, untouched |
| `.tif` | 16-bit TIFF of the image |
| `.bmp` | 8-bit grayscale bitmap for AI training. Brightness is scaled using the camera's bit depth, so the same intensity gives the same pixel value from one image to the next. |
| `session.json` (once per session) | A record of every image: number, stage position (mm), capture time, size, pixel format, and file names |

---

## 8. The Activity log

![Activity log](images/10-activity-log.png)

The **Activity log** page is a running, time-stamped record of what the app is doing. Each line looks like:

`11:58:09.368  [camera]  Simulator camera - connected`

The word in brackets says which part wrote it:

| Tag | Part of the app |
| --- | --- |
| `[shell]` | The app itself (start-up, copying the log) |
| `[capture]` | Buttons you pressed on the Capture page (for example `Start live...`) |
| `[zen]` | The link to ZEN: connecting, live view status, errors |
| `[camera]` | The simulated camera |
| `[thorlabs]` | The stage |
| `[sample]` | Sampling: `Move to … mm (image 2/10)`, `Captured image 2/10 (…)` |
| `[settings]` | Actions taken from the Settings page |

Use **Copy all** (or select some text first and click it to copy just that) and paste into a message when asking for help. **Clear** empties the log. The log holds the most recent 2,000 lines.

**A normal live-view start looks like this:**

```
[capture]  Start live...
[zen]      ZEN live starting: taking the first image...
[zen]      ZEN live running (snap -> read CZI)
[capture]  ZEN live running (snap -> read CZI)
[zen]      Live view rate: 1.8 frames/s (ZEN snap 480 ms, read+show 70 ms, 0 waiting)
```

(The numbers will differ. The last line appears a few frames in, and tells you whether the time is going on ZEN's picture-taking ("ZEN snap") or on reading and drawing the image ("read+show").)

---

## 9. Troubleshooting

First look at the yellow bar on the Capture page and the last lines of the [Activity log](#8-the-activity-log).

### Connecting to ZEN

| Message | Cause and fix |
| --- | --- |
| *ZEN: missing control token…* | No token was entered and the token file was not found. Paste the token in Settings, or check `C:\ProgramData\Carl Zeiss\ZEN APIGateway\GlobalControlToken.txt` exists. |
| *ZEN: set ExperimentName…* | The experiment name is empty. Enter the saved ZEN experiment name in Settings (no `.czexp`). |
| *ZEN connect failed: gateway not reachable…* | ZEN or its API Gateway is not running, or the port is wrong. Start ZEN, hover the Gateway tray icon to read its port, put that port in Settings, **Save settings**, and try again. |
| *ZEN connect failed: …* (some other text) | The Gateway answered but refused. Usually a wrong **token** or an experiment name ZEN cannot find. Check both. |
| Nothing happens / the simulator is used | **Use ZEN simulator** is still on, or the change was not saved. Turn it off and click **Save settings**. |

### Live view

| Message or symptom | Cause and fix |
| --- | --- |
| *ZEN API control is locked (Unsupervised API Mode is off)…* | Turn on Unsupervised API Mode in ZEN (section 5.2), then start live again. |
| *ZEN: experiment already active - stopping it and retrying…* | Something was already running in ZEN. The app tries to stop it. If live still fails, stop it in ZEN's own window. |
| *ZEN live could not get an image: …* | The app asked ZEN for pictures three times in a row and none worked. Check that the experiment's active camera is the Axiocam, that Unsupervised API Mode is on, and that ZEN is not busy. The message includes the last error. |
| *ZEN live could not get an image within 60 seconds* | The first picture never arrived. A very long exposure can cause this. Shorten the exposure in ZEN and try again. |
| *ZEN live needs ZEN's image output folder…* | ZEN did not report where it saves images. Check ZEN's image output setting and that its API is healthy. |
| Live image refreshes slowly | The exposure time is long. Shorten it in the ZEN experiment. |

### Sampling and saving

| Message or symptom | Cause and fix |
| --- | --- |
| *Connect the stage first…* / *Connect the camera first.* | Connect it, then press **Begin Sampling** again. |
| A tile says *no preview (…)* | ZEN saved the picture but the app could not read it for display. The `.czi` is still saved. Send the Activity log to the app maintainer. |
| *ZEN RunSnap finished but did not write …* | ZEN did not save the file where the app expected. Check ZEN's image output folder. |
| Sampling stops part-way with a message | The images already taken are kept. Review and save them, fix the cause, and run again. |
| *Nothing to save yet.* / *No images left to save* | There is no session, or every image was deleted. Run Begin Sampling, and keep at least one image. |
| *Not enough disk space on …* | The run would not fit on that drive. Move old session folders to another drive or a network share, or take fewer images. |
| *Disk space is getting low on …* | A warning only; the run still starts. Plan to free up space soon. |
| *Sampling is running. Wait for it to finish, or press Cancel.* | A camera or stage button was pressed during a run; it is ignored so the run is not disturbed. |
| *Saved settings are being applied… Try again in a moment.* | Settings saved during the last run are being applied to the hardware. Press **Begin Sampling** again after a few seconds. |
| *Could not connect automatically…* | The stage or camera could not be reached when the app started; the message says which and why. Fix it and use the Connect buttons, or turn off **Settings → Startup** on a PC without the hardware. |

### The stage

| Symptom | Cause and fix |
| --- | --- |
| Cannot connect to the stage | Close the Thorlabs XA and Kinesis programs. Check the USB cable and power, the **BSC202 channel** (normally 1), and that **Use Thorlabs simulator** is **off**. |
| Stage position shows `—` | The stage is not connected. |
| The stage moves the wrong way or too far | Check **Minimum** and **Maximum** under Travel limits. Press **Stop** to halt any movement. |

### Installing and updating

| Symptom | Cause and fix |
| --- | --- |
| *Publisher not trusted* when installing | `FiberImgApp.cer` has not been installed. See section 3, step 1. |
| No update appears | The app was installed from a loose `.msix`. Reinstall from the `.appinstaller` link. |
| Update download fails (404 or blocked) | The PC cannot reach GitHub Releases. Check the internet connection and firewall. |

---

## 10. Glossary

| Term | Meaning |
| --- | --- |
| **CZI** | Zeiss's image file format (`.czi`). It holds the full-quality image and its settings. |
| **ZEN** | Zeiss's microscope software. It controls the Axiocam. |
| **ZEN API Gateway** | A small background program that lets other programs, like this app, ask ZEN to take pictures. |
| **Experiment (`.czexp`)** | A saved set of imaging settings in ZEN (camera, exposure, and so on). |
| **Control token** | A secret key the app must send to the Gateway to be allowed to control ZEN. |
| **Unsupervised API Mode** | A ZEN setting that lets outside programs start pictures without someone clicking in ZEN. |
| **Axiocam 820 mono** | The Zeiss camera, a monochrome (grayscale) camera. |
| **NRT100 / BSC202** | The Thorlabs motorized stage and its controller. |
| **XA** | The Thorlabs software and SDK the app uses to talk to the controller. |
| **Session** | One sampling run: its positions and pictures, saved in one folder. |
| **TIFF / BMP / PNG** | Common image file formats. The BMP here is 8-bit grayscale for AI training. |
