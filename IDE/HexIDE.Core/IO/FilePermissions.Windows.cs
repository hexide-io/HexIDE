using System;
using System.IO;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace HexIDE.IO;

// A file's rights on Windows. A save writes a new file and puts it in the old one's place, and a new file takes its folder's rights,
// so it's made with the old one's where those aren't all its folder's. Nothing here may make a save fail: where rights can't be read
// or given, as on a FAT drive, the new file is made as any other.
internal static partial class FilePermissions
{
    /// <summary>The access list as it is stored, inherited entries and all. Null where there's no file or it doesn't say.</summary>
    /// <remarks>A link has rights of its own, and what it leads to isn't touched by reading them. What it leads to is asked for them
    /// where that's known to be on this computer.</remarks>
    [SupportedOSPlatform("windows")]
    private static byte[]? RightsOf(string path)
    {
        try
        {
            // It isn't asked whether the file exists: one whose attributes this user may not read says no.
            var file = new FileInfo(path);
            if (file.Exists && file.Attributes.HasFlag(FileAttributes.ReparsePoint) && LocalPath.Follow(path, null) is { Stays: true } followed)
                file = new FileInfo(followed.Path);
            return file.GetAccessControl(AccessControlSections.Access).GetSecurityDescriptorBinaryForm();
        }
        catch (Exception) { return null; }
    }

    [SupportedOSPlatform("windows")]
    private static byte[]? RightsOf(FileStream file)
    {
        try { return file.GetAccessControl().GetSecurityDescriptorBinaryForm(); }
        catch (Exception) { return null; }
    }

    /// <summary>Creates a file that has <paramref name="rights"/> from its first moment, but for the owner's (<see cref="NamesTheOwner"/>).
    /// Null, and no file, where all of them come from a folder, or where it can't be done.</summary>
    [SupportedOSPlatform("windows")]
    private static FileStream? CreateWith(string path, byte[] rights)
    {
        try
        {
            if (HasItsOwn(rights))
                return new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.None, 4096, FileOptions.None,
                    AsStored(WithoutTheOwners(rights)));
        }
        catch (Exception e)
        {
            // A file server may make the file and then refuse its rights. One that was there before isn't this one.
            const int fileExists = unchecked((int)0x80070050);
            if (e.HResult != fileExists)
                try { File.Delete(path); }
                catch (Exception) { }
        }
        return null;
    }

    // Whether any of them isn't marked as inherited, or the file is closed to what its folder gives. A FAT drive has no list at all.
    [SupportedOSPlatform("windows")]
    private static bool HasItsOwn(byte[] rights)
    {
        var descriptor = new RawSecurityDescriptor(rights, 0);
        if (!descriptor.ControlFlags.HasFlag(ControlFlags.DiscretionaryAclPresent))
            return false;
        if (descriptor.ControlFlags.HasFlag(ControlFlags.DiscretionaryAclProtected) || descriptor.DiscretionaryAcl is not { } entries)
            return true;
        foreach (var entry in entries)
            if (!entry.AceFlags.HasFlag(AceFlags.Inherited))
                return true;
        return false;
    }

    // Whether there's an entry for the owner, whoever that is. The new file's owner is this user, so it concerns nobody else, and it can
    // keep them from moving the file, and from changing its rights. So the file gets it last, in its place.
    [SupportedOSPlatform("windows")]
    private static bool NamesTheOwner(byte[] rights)
    {
        if (new RawSecurityDescriptor(rights, 0).DiscretionaryAcl is { } entries)
            foreach (var entry in entries)
                if (IsTheOwners(entry))
                    return true;
        return false;
    }

    [SupportedOSPlatform("windows")]
    private static bool IsTheOwners(GenericAce entry) => entry is KnownAce { SecurityIdentifier.Value: WhoeverOwnsIt };

    private const string WhoeverOwnsIt = "S-1-3-4";

    [SupportedOSPlatform("windows")]
    private static byte[] WithoutTheOwners(byte[] rights)
    {
        var descriptor = new RawSecurityDescriptor(rights, 0);
        if (descriptor.DiscretionaryAcl is not { } entries)
            return rights;
        for (var i = entries.Count - 1; i >= 0; i--)
            if (IsTheOwners(entries[i]))
                entries.RemoveAce(i);
        return Bytes(descriptor);
    }

    [SupportedOSPlatform("windows")]
    private static byte[] Bytes(RawSecurityDescriptor descriptor)
    {
        var bytes = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(bytes, 0);
        return bytes;
    }

    // The whole list goes in, inherited entries marked as such. With a file's own ones alone, Windows adds none of its folder's here,
    // and the file would be closed to its own user. A later change of the folder's rights reaches it as it reaches any other.
    [SupportedOSPlatform("windows")]
    private static FileSecurity AsStored(byte[] rights)
    {
        var security = new FileSecurity();
        security.SetSecurityDescriptorBinaryForm(rights, AccessControlSections.Access);
        return security;
    }

    /// <summary>
    /// Runs <paramref name="change"/> on a file whose <paramref name="rights"/> may keep its own user from writing to it. That user
    /// alone has any right to it until the change is made.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static void ChangeClosed(string path, byte[] rights, Action<string> change)
    {
        var opened = !MayWrite(path) && OpenToThisUserAlone(path);
        change(path);
        if (opened)
            GiveBack(path, WithoutTheOwners(rights));

        static bool MayWrite(string path)
        {
            try
            {
                using var _ = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                return true;
            }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return true; } // Another program holds it for a moment, as a virus scanner does. No right is missing.
        }
    }

    [SupportedOSPlatform("windows")]
    private static bool OpenToThisUserAlone(string path) => Give(path, () => OnlyThisUser(path));

    // Asks for what moving a file takes.
    [SupportedOSPlatform("windows")]
    private static bool MayMove(string path)
    {
        try
        {
            using var _ = new FileInfo(path).Create(FileMode.Open,
                FileSystemRights.Delete | FileSystemRights.ReadAttributes | FileSystemRights.Synchronize, FileShare.ReadWrite | FileShare.Delete,
                1, FileOptions.None, null);
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or FileNotFoundException) { return false; }
        catch (Exception) { return true; }
    }

    // Where this is refused, the file stays closed to everybody else, and the save goes on.
    [SupportedOSPlatform("windows")]
    private static void GiveBack(string path, byte[] rights) => Give(path, () => Closed(rights));

    [SupportedOSPlatform("windows")]
    private static bool Give(string path, Func<FileSecurity> rights)
    {
        try
        {
            new FileInfo(path).SetAccessControl(rights());
            return true;
        }
        catch (Exception) { return false; }
    }

    // Given to a file that's there already, a list open to its folder would have Windows add the folder's entries as they are now, and
    // those can be more than the old file had. So it's closed to the folder, and has the same entries.
    [SupportedOSPlatform("windows")]
    private static FileSecurity Closed(byte[] rights)
    {
        var descriptor = new RawSecurityDescriptor(rights, 0);
        if (descriptor.DiscretionaryAcl is { } entries)
            foreach (var entry in entries)
                entry.AceFlags &= ~AceFlags.Inherited;
        descriptor.SetFlags(descriptor.ControlFlags | ControlFlags.DiscretionaryAclProtected);
        return AsStored(Bytes(descriptor));
    }

    // The file is this user's own. A file server may know them by another name than this computer does, and tells it as the owner's. A
    // Samba server goes by that name alone. Administrators own what this user makes as one of them, and get nothing here for that.
    [SupportedOSPlatform("windows")]
    private static FileSecurity OnlyThisUser(string path)
    {
        using var identity = WindowsIdentity.GetCurrent();
        SecurityIdentifier? owner = null;
        try { owner = new FileInfo(path).GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier; }
        catch (Exception) { }
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var user in new[] { identity.User, new SecurityIdentifier(WhoeverOwnsIt), owner })
            if (user is not null && !user.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid))
                security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, AccessControlType.Allow));
        return security;
    }
}
