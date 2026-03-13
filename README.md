# 🎧 WindioEngine

**WindioEngine** is an ultra-lightweight, high-performance audio control system for Windows. It provides a software-defined mixer that intercepts, routes, and manages application-specific audio streams independently, without requiring physical virtual cables or third-party hardware drivers.

Built from the ground up in C#, WindioEngine is designed for power users and streamers who need granular control over their audio stack with near-zero latency and minimal CPU overhead.

---

## 🚀 The "Windio" Advantage

* **Driverless Architecture:** Leverages the modern `ApplicationLoopback` API to capture process audio (Chrome, Spotify, Games) without installing virtual audio devices.
* **SIMD Accelerated Mixing:** Uses `System.Runtime.Intrinsics` to process audio volume math in parallel, keeping CPU usage below **1%**.
* **Zero-Allocation Pipeline:** Engineered for real-time stability. By using `ArrayPool` and `unsafe` memory management, the engine avoids Garbage Collection (GC) stutters.
* **Headless-First Design:** The engine runs as a high-priority background service, managed by a lightweight WinUI 3 flyout that lives in your system tray.
* **Pro-Audio Scheduling:** Automatically registers threads with the Windows **MMCSS** (Multimedia Class Scheduler Service) to prevent audio dropouts during high CPU load.

---

## 🏗 System Architecture

The project follows a "Hub and Spoke" model. The **WindioEngine** acts as the central hub, while various applications and hardware devices act as the spokes.

![System Architecture Diagram](https://via.placeholder.com/800x400?text=WindioEngine+Architecture+Diagram)

---

## 🛠 Technical Stack

* **Language:** C# 12 / .NET 8+
* **Audio Engine:** `Windows.Media.Audio` (AudioGraph)
* **Low-Level Interop:** P/Invoke (Win32 API: `avrt.dll`, `user32.dll`)
* **UI Framework:** WinUI 3 / Windows App SDK
