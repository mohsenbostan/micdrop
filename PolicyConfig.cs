using System.Runtime.InteropServices;

namespace MicDrop;

// Undocumented Windows COM interface used by SoundVolumeView / NirCmd to set the
// default audio endpoint. Stable since Vista. Lets us flip the default mic without
// any external tool.
//
// Every method is [PreserveSig] returning the raw HRESULT, so the vtable layout
// matches exactly and we can read the result of SetDefaultEndpoint.

internal enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

[ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPolicyConfig
{
    [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr ppFormat);
    [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, bool bDefault, IntPtr ppFormat);
    [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName);
    [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pEndpointFormat, IntPtr pMixFormat);
    [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, bool bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
    [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pmftPeriod);
    [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pMode);
    [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr mode);
    [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, bool bFxStore, IntPtr key, IntPtr pv);
    [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, bool bFxStore, IntPtr key, IntPtr pv);
    [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, ERole role);
    [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, bool bVisible);
}

[ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
internal class CPolicyConfigClient { }

internal static class DefaultDevice
{
    // Set the given endpoint (MMDevice.ID) as default for all three roles.
    // Throws with the failing HRESULT if Windows rejects the call.
    public static void Set(string deviceId)
    {
        var client = (IPolicyConfig)new CPolicyConfigClient();
        try
        {
            Check(client.SetDefaultEndpoint(deviceId, ERole.eConsole), "eConsole");
            Check(client.SetDefaultEndpoint(deviceId, ERole.eMultimedia), "eMultimedia");
            Check(client.SetDefaultEndpoint(deviceId, ERole.eCommunications), "eCommunications");
        }
        finally
        {
            Marshal.ReleaseComObject(client);
        }
    }

    private static void Check(int hr, string role)
    {
        if (hr != 0)
            throw new COMException($"SetDefaultEndpoint({role}) failed", hr);
    }
}
