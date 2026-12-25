# HoldToRemind (松手记)

[中文说明](README.zh-CN.md)

Hold the **left Alt** key, say in Chinese "明天下午三点开会" (meeting tomorrow at 3 pm) and let go. The reminder is saved, and a popup appears on your PC at 14:50, 10 minutes before.

![Hold left Alt and speak, release to save, get a popup 10 minutes before (illustration with made-up data)](example.en.png)

| Hold and speak | Four sounds | Choose the key | Use the mouse | Undo a delete |
|:-:|:-:|:-:|:-:|:-:|
| <a href="pictures/1-speak.png"><img src="pictures/1-speak.png" alt="Hold left Alt and speak, release to save, get a popup 10 minutes before" width="140"></a> | <a href="pictures/2-sounds.png"><img src="pictures/2-sounds.png" alt="Four sets of sounds" width="140"></a> | <a href="pictures/3-key.png"><img src="pictures/3-key.png" alt="Choose the key to hold" width="140"></a> | <a href="pictures/4-microphone.png"><img src="pictures/4-microphone.png" alt="Or hold the microphone button with the mouse, or type" width="140"></a> | <a href="pictures/5-undo.png"><img src="pictures/5-undo.png" alt="Select all, delete, and undo in the reminder list" width="140"></a> |

The pictures are illustrations with made-up data. The app is in Chinese.

Speech is recognized on your own computer. Nothing is sent over the internet, and recordings are not saved.

> **It understands spoken Chinese only**, and the app itself is in Chinese. The installer is in Chinese and English.

> This is version 2.0. It has been installed and tried on one Windows PC. Uninstalling has only been tested in a simulated Windows environment. Starting with Windows, other computers, microphones, accents and several monitors have not been tested yet. Names and special terms may be misheard. Please report problems in Issues.

## Install

1. Open the [download page](https://github.com/Ethan888377/hold-to-remind/releases/latest) and click **HoldToRemind-Setup.exe** under Assets (about 170 MB, speech model included)
2. Double-click the downloaded file and click Install
3. When it says Installed, hold left Alt and try a sentence in Chinese

It is installed in `%LOCALAPPDATA%\hold-to-remind` for the current user only, and starts with Windows. To update, run the new installer. Your saved reminders are kept.

To uninstall: Windows Settings > Apps, find "松手记 HoldToRemind" and click Uninstall.

### If Windows shows a security warning

The installer has no paid digital signature, so Windows does not recognize it and may warn you. Make sure the file came from this page, then:

| Warning | What to do |
|---|---|
| The browser says the file "isn't commonly downloaded" or may be harmful | Click "…" next to the warning and choose Keep |
| Blue window "Windows protected your PC" | Click More info, then Run anyway |
| "Smart App Control blocked…" | This PC only runs signed or well-known apps and offers no "Run anyway", so the app can't be installed for now. Turning this protection off just for this app is not recommended |
| Your antivirus blocks it | If you are unsure, don't install it, or install from source as described below |

### Install from source

If you prefer not to run a ready-made installer, your own PC can build the app from the source code: click the green **Code** button > **Download ZIP** (about 170 MB), right-click the ZIP and choose Extract All, then double-click `install.cmd` in the extracted folder. It uses the compiler that comes with Windows. An app installed this way is removed with `uninstall.cmd`, which also deletes your saved reminders.

The scripts that build the installer are in the `installer` folder.

## Use

1. Hold **left Alt** for half a second. When "正在听" (listening) appears, say the time and the task
2. Release the key. Recording stops, and a second or two later the reminder is saved and shown
3. If it misheard you, click "撤销" (undo) and say it again
4. The popup appears 10 minutes before. Choose "知道了" (got it) or "到点再提醒一次" (remind me again at the time)

A short press of left Alt and combinations such as Alt+Tab and Alt+F4 work as before. Pressing any other key while recording cancels it. You can also double-click the HoldToRemind icon at the bottom right of the screen to create a reminder: type it, or hold the microphone button with the mouse while you speak and let go to save.

Examples:

| Say | Meaning | Popup |
|---|---|---|
| 明天下午三点开会 | Meeting tomorrow at 3 pm | Tomorrow 14:50 |
| 周五上午九点半交周报 | Weekly report due Friday 9:30 am | Friday 9:20 |
| 25 号晚上八点给家里打电话 | Call home on the 25th at 8 pm | The 25th, 19:50 |
| 两小时后去银行 | Go to the bank in two hours | In 1 hour 50 minutes |
| 下午三点开会，提前半小时提醒我 | Meeting at 3 pm, remind me half an hour before | 14:30 |
| 下午三点开会，准时提醒我 | Meeting at 3 pm, remind me on time | 15:00 |

- With less than 10 minutes left, the popup comes at the time itself
- "三点" (three o'clock) alone means the next 3 o'clock, but never the one in the middle of the night
- If no time was heard, nothing is saved, and you can say it again or correct the text. If the date is doubtful, it is saved with a note in red
- Reminders missed while the PC was off or asleep are shown when it is back on

Right-click the icon to see and delete reminders, to open the settings, or to exit.

### Settings

Double-click the icon and click "设置" (settings) at the bottom left of the window, or right-click the icon and choose "设置". Changes count at once.

- **Sounds**: 竖琴 (harp), 木琴 (marimba), 轻点 (tap) or 涟漪 (ripple). Click one to hear and choose it. The switch turns all sounds off; popups still appear
- **Key to hold**: left Alt, right Alt, right Ctrl, CapsLock, F1 to F12 and others

## Requirements

- 64-bit Windows 10 or 11
- A microphone
- About 280 MB of disk space, plus about 170 MB for the installer, which you can delete afterwards
- About 350 MB of memory while recognizing speech, released after 5 minutes without use

No internet connection, administrator rights or other software needed.

## If it can't hear you

- Settings > Privacy & security > Microphone: turn on "Microphone access" and "Let desktop apps access your microphone"
- Settings > System > Sound > Input: check that the microphone you are using is selected

## Known limits

- Chinese speech only. Names, special terms and very short words may be misheard, so take a look at the result
- Up to 60 seconds at a time
- No repeating reminders, such as "every day at 8"
- No popups while the PC is off or asleep, or the app is closed
- Hold-to-talk does not respond while you are using a program that runs as administrator
- Holding Alt for more than half a second to Alt+click or Alt+drag starts a recording, and the first click may arrive without Alt. If you do this often, choose another key
- It may conflict with other software that uses a long press of left Alt. Choose another key in that case
- To notice the held key, the app listens to the keyboard. It only checks for the key you chose and does not record what you type
- The app has no digital signature, so some antivirus software may block it

Reminders are stored only on your PC, in `%LOCALAPPDATA%\hold-to-remind\reminders.txt`.

## Credits

Speech recognition uses the [SenseVoice](https://github.com/FunAudioLLM/SenseVoice) model (by the FunASR / FunAudioLLM team at Alibaba), [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) and [ONNX Runtime](https://github.com/microsoft/onnxruntime). Their licenses are in `engine/licenses`.

The letters are Songshouji Round, a reduced and renamed version of JiangChengYuanTi (江城圆体) 3.6 by LiuPeng (刘鹏), under the SIL Open Font License 1.1 (`fonts/OFL.txt`).

The sounds come from several sources with their own licenses, listed in [sounds/LICENSES.md](sounds/LICENSES.md).

## License

Copyright (C) 2026 Ethan. The code is under the [GNU General Public License, version 3 only](LICENSE): you may use, change and share it, but if you publish a changed version, you must also publish its source code under the same license and keep the copyright notice.

- **Name and logo** are not licensed with the code. A changed version needs another name and another logo, see [NOTICE.md](NOTICE.md).
- **The speech model, the font and the sounds** have their own licenses, see Credits.
- **V1 and V2** were published under the MIT License, which stays valid for them. The GPL applies to everything after V2.
