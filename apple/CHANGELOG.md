# Hopdrop for macOS

macOS versions and tags (`macos-v<version>`) are separate from the other
platforms'. A release takes its notes from the section named after its version.

## 0.1.8

- Clicking a device sends your pocket to it again, and you can drag things onto a device again. In 0.1.7, devices in the orbit ignored the pointer.

## 0.1.7

- Stop redrawing in the background when idle or after closing the window, so Hopdrop no longer floods macOS performance logs or keeps waking the display loop while hidden.
- Clicking the menu bar icon now brings Hopdrop to the front even when another app is active or after a restart with Open at login on.

## 0.1.6

- Clicking the menu bar or Dock icon now opens the window after a restart with Open at login on.
- Hopdrop now starts receiving right after you sign in, even before you open the window.

## 0.1.5

- Buttons take clicks anywhere on them, not just on their icon: the light/dark, History and Settings buttons and the device bubbles no longer ignore a click near their edge.
- Entering the code or link of a device you've paired already says so, instead of pairing again.

## 0.1.4

- Devices side by side find each other with a VPN on, or a proxy in TUN mode.
- Pairing stays in step on both sides: forgetting a device tells it, so it forgets this Mac too, and a new device name reaches paired devices on its own.
- The disk image shows where to drag Hopdrop.
- Clicking a suggestion under the search field closes the list.
- Placeholders in text fields no longer jump when the cursor goes in.
- The pointer no longer flickers over codes and links to copy.

## 0.1.3

- Closing the window no longer minimizes it: Hopdrop keeps running in the Dock, and clicking its icon opens the window again.

## 0.1.2

- Send with Hopdrop from the Share menu in Finder and other apps. macOS adds it switched off: Settings › General takes you to the switch.
- Closing the window keeps Hopdrop in the Dock. Quit from the Dock, the menu bar or ⌘Q.
- Click the menu bar icon to open Hopdrop. Right-click it for files, the clipboard, codes, who can see this Mac, pausing transfers, settings and updates.
- Remove the file in your pocket with its ×.
- The × on shelf items no longer flickers.

## 0.1.1

- Downloads as a disk image: open it and drag Hopdrop to Applications.

## 0.1.0

- First release for macOS.
- Send files and text to devices nearby, or to anyone far away with a code, QR or link.
- Works with LocalSend.
- Updates from inside the app: Settings › About, with automatic updates on by default.
- In English, 简体中文, 繁體中文, Español, Français, Deutsch, 日本語 and Português (Brasil).
