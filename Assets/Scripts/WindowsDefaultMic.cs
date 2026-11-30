using System;
using System.Runtime.InteropServices;
using UnityEngine;

// =====================================================================================
//  WindowsDefaultMic — makes the headset's microphone the Windows default recording device
//  while voice control is listening, and puts the old default back afterwards.
//
//  Windows speech recognition (what VoiceControl uses) can only hear Windows' DEFAULT input, so
//  without this the laptop's or desk's microphone would be used instead of the Quest's.
//  It finds an active recording device whose name contains one of nameParts (e.g.
//  "Headset Microphone (Oculus Virtual Audio Device)" over Link / Air Link) and sets it as the
//  default for both "Default Device" and "Default Communication Device".
//  Windows only; elsewhere it does nothing.
// =====================================================================================

public static class WindowsDefaultMic
{
    static string previousConsole, previousComms;   // the defaults before we switched (to restore)

    /// <summary>
    /// Make the first active input whose name contains one of nameParts the Windows default.
    /// Returns its name, or null if none was found (or this isn't Windows).
    /// </summary>
    public static string UseHeadsetMic(string[] nameParts)
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDeviceCollection devices;
            Check(enumerator.EnumAudioEndpoints(EDataFlow.Capture, DeviceStateActive, out devices));
            uint count;
            Check(devices.GetCount(out count));
            for (uint i = 0; i < count; i++)
            {
                IMMDevice device;
                if (devices.Item(i, out device) != 0) continue;
                string name = FriendlyName(device);
                if (name == null || !Matches(name, nameParts)) continue;
                string id;
                Check(device.GetId(out id));

                string current = DefaultId(enumerator, ERole.Console);
                if (current == id)
                {
                    Debug.Log("WindowsDefaultMic: \"" + name + "\" is already the default microphone.");
                    return name;
                }
                if (previousConsole == null)
                {
                    previousConsole = current;
                    previousComms = DefaultId(enumerator, ERole.Communications);
                }
                var policy = (IPolicyConfig)new PolicyConfigClient();
                Check(policy.SetDefaultEndpoint(id, ERole.Console));
                Check(policy.SetDefaultEndpoint(id, ERole.Multimedia));
                Check(policy.SetDefaultEndpoint(id, ERole.Communications));
                Debug.Log("WindowsDefaultMic: made \"" + name + "\" the default microphone (put back when voice control stops).");
                return name;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("WindowsDefaultMic: couldn't set the headset microphone as the default. " + e.Message);
        }
#endif
        return null;
    }

    /// <summary>The name of Windows' current default recording device, or null if there is none (or this isn't Windows).</summary>
    public static string DefaultMicName()
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice d;
            if (enumerator.GetDefaultAudioEndpoint(EDataFlow.Capture, ERole.Console, out d) != 0 || d == null) return null;
            return FriendlyName(d);
        }
        catch (Exception e)
        {
            Debug.LogWarning("WindowsDefaultMic: couldn't read the default microphone. " + e.Message);
        }
#endif
        return null;
    }

    /// <summary>Put back the default microphone we replaced (if we replaced one).</summary>
    public static void Restore()
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        if (previousConsole == null) return;
        try
        {
            var policy = (IPolicyConfig)new PolicyConfigClient();
            policy.SetDefaultEndpoint(previousConsole, ERole.Console);
            policy.SetDefaultEndpoint(previousConsole, ERole.Multimedia);
            policy.SetDefaultEndpoint(previousComms ?? previousConsole, ERole.Communications);
            Debug.Log("WindowsDefaultMic: put the previous default microphone back.");
        }
        catch (Exception e)
        {
            Debug.LogWarning("WindowsDefaultMic: couldn't restore the previous default microphone. " + e.Message);
        }
        previousConsole = previousComms = null;
#endif
    }

    static bool Matches(string name, string[] parts)
    {
        string n = name.ToLowerInvariant();
        foreach (string p in parts) if (n.Contains(p)) return true;
        return false;
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook() { Application.quitting += Restore; }

    static void Check(int hr) { if (hr != 0) Marshal.ThrowExceptionForHR(hr); }

    static string DefaultId(IMMDeviceEnumerator e, ERole role)
    {
        IMMDevice d;
        if (e.GetDefaultAudioEndpoint(EDataFlow.Capture, role, out d) != 0 || d == null) return null;
        string id;
        return d.GetId(out id) == 0 ? id : null;
    }

    static string FriendlyName(IMMDevice device)
    {
        IPropertyStore store;
        if (device.OpenPropertyStore(0 /* STGM_READ */, out store) != 0 || store == null) return null;
        var key = new PropertyKey { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
        PropVariant v;
        if (store.GetValue(ref key, out v) != 0) return null;
        try { return v.vt == 31 /* VT_LPWSTR */ ? Marshal.PtrToStringUni(v.pointer) : null; }
        finally { PropVariantClear(ref v); }
    }

    const uint DeviceStateActive = 1;
    enum EDataFlow { Render = 0, Capture = 1, All = 2 }
    enum ERole { Console = 0, Multimedia = 1, Communications = 2 }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey { public Guid fmtid; public int pid; }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr pointer;
    }

    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant pvar);

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyConfigClient { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, uint stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice device);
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
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, out IntPtr iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out uint state);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    // Undocumented but long-stable (Windows 7 to 11); the methods before SetDefaultEndpoint are
    // only placeholders that keep the order of the interface.
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(IntPtr a, IntPtr b);
        [PreserveSig] int GetDeviceFormat(IntPtr a, int b, IntPtr c);
        [PreserveSig] int ResetDeviceFormat(IntPtr a);
        [PreserveSig] int SetDeviceFormat(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int GetProcessingPeriod(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetProcessingPeriod(IntPtr a, IntPtr b);
        [PreserveSig] int GetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int SetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int GetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ERole role);
        [PreserveSig] int SetEndpointVisibility(IntPtr a, int b);
    }
#endif
}
