<p align="center"><img src="src/Face/Assets/face.png" width="96" alt=""></p>
<h1 align="center">Face</h1>
<p align="center">A bouncer for your apps. It only knows one face: yours.</p>

<p align="center"><img src="docs/card.png" width="300" alt="A lock card that says Diary is locked, with the camera picture in a ring and a PIN box"> &nbsp; <img src="docs/apps.png" width="480" alt="The list of locked apps"></p>

You know when you hand someone your laptop "for one second" and suddenly they're in your chats? Face is for that.

Pick the apps you want locked. When one opens, a lock card takes its place until Face sees you. That usually takes a second or two, and there's a PIN for bad hair days and dark rooms.

## Get it

1. Download **Face.exe** from [Releases](https://github.com/raidingrain6/Face/releases/latest). You need Windows 10 (version 2004 or newer) or Windows 11, and a webcam.
2. Open it and press **Install**. No administrator rights needed.
3. Choose a PIN, show it your face, pick your apps.

Windows may say it doesn't recognise the app, because I haven't paid for a certificate. Press **More info**, then **Run anyway**, or [build it yourself](#build-it-yourself).

To remove it, use **Installed apps** in Windows Settings like for anything else.

## What it does

- **Locks any normal app**: chats, browsers, photos, games, Store apps.
- **Spots photos.** If it isn't sure you're a real person, it asks you to turn your head. You can make it ask every time.
- **Locks again by itself** when you've been away from an app, when you lock Windows, or when the PC sleeps. You choose how long.
- **Guards itself.** Settings, pausing and quitting all need your face or PIN. If someone force-closes it, it comes back.
- **Slows down guessing.** Five wrong PINs and you wait 30 seconds. Keep guessing and it grows to an hour.
- **Keeps a list** of who got in and who didn't.
- **Knows more than one face**, for glasses or for someone you trust.

<p align="center"><img src="docs/activity.png" width="410" alt="The activity page, listing unlocks and wrong tries"> <img src="docs/settings.png" width="410" alt="The settings page"></p>

## What it can't do

Please read this bit. Face stops people who are being nosy. It doesn't stop someone who knows computers and has time alone with yours.

- It hides windows. **It doesn't encrypt your files**, so they can still be opened from File Explorer or another program.
- Someone signed in as you who knows what they're doing can get around it. For real protection, lock Windows (<kbd>Win</kbd> + <kbd>L</kbd>) and turn on BitLocker.
- Programs running as administrator can't be hidden. Face puts its card on top and warns you.
- A normal webcam can't see depth. The photo check is good, but a determined person with a video of you might fool it. A twin might too.

## Your privacy

Face works offline and never sends anything anywhere. No pictures are saved. It keeps lists of numbers that describe your face, encrypted so that only your Windows account can read them. The camera is only on while a lock card is waiting for you, or while you're adding a face.

## How well it works

I tested the recognition on [Labeled Faces in the Wild](https://en.wikipedia.org/wiki/Labeled_Faces_in_the_Wild), a public set of news photos. With 610 people learned from three photos each:

| | |
|---|---|
| The right person, one photo | recognised 98.5% of the time |
| The wrong person, one photo | let in 11 times out of 1,286,490 |

The app wants four matching frames, not one. Webcams and lighting differ, so your numbers will too.

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/raidingrain6/Face
cd Face
dotnet run --project src/Face                                    # run it
dotnet test tests/Face.Tests --filter "Category!=Desktop"        # quick tests
dotnet test tests/Face.Tests --filter "Category=Desktop"         # opens real windows for a minute
dotnet publish src/Face -c Release -o out                        # makes Face.exe
```

| Folder | What's in it |
|---|---|
| `src/Face/Vision` | Camera, finding and comparing faces, the photo check |
| `src/Face/Guard` | Spotting and hiding the windows of locked apps |
| `src/Face/Core` | Rules, PIN, storage, installing |
| `src/Face/UI` | Everything you see |
| `tools/Measure` | Produces the numbers in the table above |

## Thanks to

[YuNet](https://github.com/opencv/opencv_zoo/tree/main/models/face_detection_yunet) finds faces, [SFace](https://github.com/opencv/opencv_zoo/tree/main/models/face_recognition_sface) compares them, and [Silent-Face-Anti-Spoofing](https://github.com/minivision-ai/Silent-Face-Anti-Spoofing) spots photos, all running on [ONNX Runtime](https://onnxruntime.ai). Details are in [THIRD-PARTY.md](THIRD-PARTY.md). The face in the pictures here is a drawing.

Face itself is under the [MIT licence](LICENSE).
