using System.Runtime.InteropServices;

namespace AcCareerCore.Services;

/// <summary>
/// Thin P/Invoke wrapper for NTFS directory junctions and hardlinks used by the car cloning system.
/// </summary>
internal static class NativeLinkInterop
{
    // SYMBOLIC_LINK_FLAG_DIRECTORY: the link target is a directory (junction).
    // SYMBOLIC_LINK_FLAG_ALLOW_UNPRIVILEGED_CREATE: lets non-elevated processes create junctions
    // when Developer Mode is enabled; without it only administrators can create symlinks.
    private const uint SymbolicLinkFlagDirectory = 0x1;
    private const uint SymbolicLinkFlagAllowUnprivilegedCreate = 0x2;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateSymbolicLinkW(string linkPath, string targetPath, uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLinkW(string linkPath, string existingFileName, IntPtr securityAttributes);

    public static bool TryCreateDirectoryJunction(string linkPath, string targetPath)
    {
        if (CreateSymbolicLinkW(linkPath, targetPath, SymbolicLinkFlagDirectory | SymbolicLinkFlagAllowUnprivilegedCreate))
        {
            return true;
        }

        // Retry without the unprivileged flag (elevated process / legacy policy).
        return CreateSymbolicLinkW(linkPath, targetPath, SymbolicLinkFlagDirectory);
    }

    public static bool TryCreateHardLink(string linkPath, string existingFileName)
    {
        return CreateHardLinkW(linkPath, existingFileName, IntPtr.Zero);
    }
}