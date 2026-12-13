using Stump.Core.Attributes;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;

namespace Stump.Server.BaseServer.Network
{
    public enum VersionCheckingSeverity
    {
        /// <summary>
        /// Do not check version
        /// </summary>
        None,
        /// <summary>
        /// Check major minor and release values
        /// </summary>
        Light,
        /// <summary>
        /// Check revision value too
        /// </summary>
        Medium,
        /// <summary>
        /// Check all values
        /// </summary>
        Heavy,
    }

    public static class VersionExtension
    {
        /// <summary>
        ///   Define the severity of the client version checking. Set to Light/NoCheck if you have any bugs with it.
        /// </summary>
        [Variable(true)]
        public static VersionCheckingSeverity Severity = VersionCheckingSeverity.Light;

        /// <summary>
        /// Version for the client. 2.73 wire format: major, minor, code, build, buildType.
        /// The 2.73 client reports 2.73.3.14 (DofusClientMain overrides BuildInfos.VERSION
        /// with the real app version at boot).
        /// </summary>
        [Variable(true)]
        public static Version ExpectedVersion = new Version(2, 73, 3, 14, (sbyte) BuildTypeEnum.RELEASE);

        /// <summary>
        /// Protocol build string sent in ProtocolRequired (2.73). Must match the client's
        /// Metadata.PROTOCOL_BUILD exactly (strict string comparison in HandshakeFrame).
        /// </summary>
        [Variable(true)]
        public static string ProtocolBuild = "1.0.3+56e1f37";

        /// <summary>
        /// Compare the given version and the required version
        /// </summary>
        /// <param name="versionToCompare"></param>
        /// <returns></returns>
        public static bool IsUpToDate(this Version versionToCompare)
        {
            switch (Severity)
            {
                case VersionCheckingSeverity.None:
                    return true;
                case VersionCheckingSeverity.Light:
                    return ExpectedVersion.Major == versionToCompare.Major &&
                           ExpectedVersion.Minor == versionToCompare.Minor &&
                           ExpectedVersion.Code == versionToCompare.Code;
                case VersionCheckingSeverity.Medium:
                case VersionCheckingSeverity.Heavy:
                    return ExpectedVersion.Major == versionToCompare.Major &&
                           ExpectedVersion.Minor == versionToCompare.Minor &&
                           ExpectedVersion.Code == versionToCompare.Code &&
                           ExpectedVersion.Build == versionToCompare.Build;
            }
            
            return false;
        }
    }
}