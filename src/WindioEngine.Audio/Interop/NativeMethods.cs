using System.Runtime.InteropServices;

namespace WindioEngine.Audio;

internal static partial class NativeMethods
{
    internal const string ProAudioTaskName = "Pro Audio";

    [LibraryImport("avrt.dll", EntryPoint = "AvSetMmThreadCharacteristicsW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    internal static partial IntPtr AvSetMmThreadCharacteristics(string taskName, out uint taskIndex);

    [LibraryImport("avrt.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool AvRevertMmThreadCharacteristics(IntPtr avrtHandle);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool UnregisterHotKey(IntPtr hWnd, int id);

    internal static byte[] SerializeActivationParams(AudioClientActivationParams activationParams)
    {
        var size = Marshal.SizeOf<AudioClientActivationParams>();
        var buffer = new byte[size];
        var pointer = Marshal.AllocHGlobal(size);

        try
        {
            Marshal.StructureToPtr(activationParams, pointer, fDeleteOld: false);
            Marshal.Copy(pointer, buffer, 0, size);
            return buffer;
        }
        finally
        {
            Marshal.FreeHGlobal(pointer);
        }
    }

    internal enum AudioClientActivationType
    {
        Default = 0,
        ProcessLoopback = 1,
    }

    internal enum ProcessLoopbackMode
    {
        IncludeTargetProcessTree = 0,
        ExcludeTargetProcessTree = 1,
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AudioClientProcessLoopbackParams
    {
        internal uint ProcessId;
        internal ProcessLoopbackMode ProcessLoopbackMode;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AudioClientActivationParams
    {
        internal AudioClientActivationType ActivationType;
        internal AudioClientProcessLoopbackParams ProcessLoopbackParams;
    }

    [Flags]
    internal enum HotKeyModifiers : uint
    {
        None = 0x0000,
        Alt = 0x0001,
        Control = 0x0002,
        Shift = 0x0004,
        Win = 0x0008,
        NoRepeat = 0x4000,
    }
}


