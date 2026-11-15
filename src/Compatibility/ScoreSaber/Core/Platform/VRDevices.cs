using Legato.XR;
using UnityEngine.XR;

namespace ScoreSaber.Core.Platform {
    internal static class VRDevices {
        internal static string GetDeviceHMD() => XrDeviceDiscovery.DescribeHeadset(SteamSettings.HMDName);
        internal static string GetDeviceControllerLeft() => XrDeviceDiscovery.DescribeController(XRNode.LeftHand, InputDeviceCharacteristics.Left);
        internal static string GetDeviceControllerRight() => XrDeviceDiscovery.DescribeController(XRNode.RightHand, InputDeviceCharacteristics.Right);

        internal static string GetLegacyHMDFriendlyName(int hmd) {
            if (hmd == 1) return "Oculus Rift CV1";
            if (hmd == 2) return "HTC VIVE";
            if (hmd == 4) return "HTC VIVE Pro";
            if (hmd == 8) return "Windows Mixed Reality";
            if (hmd == 16) return "Oculus Rift S";
            if (hmd == 32) return "Oculus Quest";
            if (hmd == 64) return "Valve Index";
            if (hmd == 128) return "HTC VIVE Cosmos";
            return "Unknown";
        }
    }
}
