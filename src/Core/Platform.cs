using System;

namespace SentriPet
{
    /// <summary>Name and version.</summary>
    static class AppInfo
    {
        public const string Name = "SentriPet";
        public const string Version = "2.8.0";
        public const string Website = "https://daven55663.github.io/SentriPet-AI/";
        public const string Repository = "https://github.com/daven55663/SentriPet-AI";
        public const string Donate = "https://www.paypal.com/paypalme/OUTIEN";   // a voluntary donation through PayPal
    }

    /// <summary>Which operating system we run on.</summary>
    static class Os
    {
        public static readonly bool Windows = OperatingSystem.IsWindows();
        public static readonly bool Mac = OperatingSystem.IsMacOS();
        public static readonly bool Linux = OperatingSystem.IsLinux();

        public static string Name { get { return Windows ? "Windows" : Mac ? "macOS" : Linux ? "Linux" : "Unix"; } }
    }
}
