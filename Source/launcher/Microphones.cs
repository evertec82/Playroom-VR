// PlayroomNative launcher: the PC's microphones, by the names the game's audio library (SDL, WASAPI) gives them.
// License: GPL-2.0-only (see LICENSE).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PlayroomNative
{
    static class Microphones
    {
        // Friendly names of the active capture devices ("Microphone (USB Audio)"); empty when Windows lists none.
        // SDL opens a device by exactly this name, so it is what ANYPS5_AUDIO_IN_DEVICE takes.
        public static List<string> Names()
        {
            var names = new List<string>();
            IMMDeviceEnumerator enumerator = null;
            IMMDeviceCollection devices = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                if (enumerator.EnumAudioEndpoints(EDataFlowCapture, DeviceStateActive, out devices) != 0) return names;
                uint count;
                devices.GetCount(out count);
                for (uint index = 0; index < count; ++index)
                {
                    IMMDevice device;
                    if (devices.Item(index, out device) != 0) continue;
                    IPropertyStore store;
                    if (device.OpenPropertyStore(StgmRead, out store) == 0)
                    {
                        var key = FriendlyNameKey;
                        PropVariant value;
                        if (store.GetValue(ref key, out value) == 0)
                        {
                            if (value.vt == VtLpwstr && value.pointer != IntPtr.Zero) names.Add(Marshal.PtrToStringUni(value.pointer));
                            PropVariantClear(ref value);
                        }
                        Marshal.ReleaseComObject(store);
                    }
                    Marshal.ReleaseComObject(device);
                }
            }
            catch (COMException) { }
            finally
            {
                if (devices != null) Marshal.ReleaseComObject(devices);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }
            names.Sort(StringComparer.CurrentCultureIgnoreCase);
            return names;
        }

        const int EDataFlowCapture = 1;
        const int DeviceStateActive = 1;
        const int StgmRead = 0;
        const ushort VtLpwstr = 31;
        static readonly PropertyKey FriendlyNameKey = new PropertyKey { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };

        [StructLayout(LayoutKind.Sequential)]
        struct PropertyKey { public Guid fmtid; public int pid; }

        [StructLayout(LayoutKind.Sequential)]
        struct PropVariant { public ushort vt; public ushort r1, r2, r3; public IntPtr pointer; public IntPtr extra; }

        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PropVariant value);

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int Item(uint index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
            [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        }
    }
}
