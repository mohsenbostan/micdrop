using System.Runtime.InteropServices;

namespace MicDrop;

// Undocumented Windows COM interface used by SoundVolumeView / NirCmd to set the
// default audio endpoint. Stable since Vista. Lets us flip the default mic without
// any external tool.

internal enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

[Guid("f8679f50-850a-41cf-9c72-430f290290c8")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPolicyConfig
{
    int GetMixFormat(string pszDeviceName, IntPtr ppFormat);
    int GetDeviceFormat(string pszDeviceName, bool bDefault, IntPtr ppFormat);
    int ResetDeviceFormat(string pszDeviceName);
    int SetDeviceFormat(string pszDeviceName, IntPtr pEndpointFormat, IntPtr pMixFormat);
    int GetProcessingPeriod(string pszDeviceName, bool bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
    int SetProcessingPeriod(string pszDeviceName, IntPtr pmftPeriod);
    int GetShareMode(string pszDeviceName, IntPtr pMode);
    int SetShareMode(string pszDeviceName, IntPtr mode);
    int GetPropertyValue(string pszDeviceName, bool bFxStore, IntPtr key, IntPtr pv);
    int SetPropertyValue(string pszDeviceName, bool bFxStore, IntPtr key, IntPtr pv);
    int SetDefaultEndpoint(string pszDeviceName, ERole role);
    int SetEndpointVisibility(string pszDeviceName, bool bVisible);
}

[ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
internal class CPolicyConfigClient { }

internal static class DefaultDevice
{
    // Set the given endpoint (MMDevice.ID) as default for all three roles.
    public static void Set(string deviceId)
    {
        var client = (IPolicyConfig)new CPolicyConfigClient();
        try
        {
            client.SetDefaultEndpoint(deviceId, ERole.eConsole);
            client.SetDefaultEndpoint(deviceId, ERole.eMultimedia);
            client.SetDefaultEndpoint(deviceId, ERole.eCommunications);
        }
        finally
        {
            Marshal.ReleaseComObject(client);
        }
    }
}
