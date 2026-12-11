using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Tarkyz.Core.Storage;

/// <summary>
/// The folder the service trusts its rules to. Any Windows user may create folders in
/// ProgramData, so one that was put there by somebody else is never used: the service has
/// every right on the PC, and must not be led to another place by a link.
/// </summary>
public static class DataFolder
{
    public static void Protect(string path)
    {
        using (var me = WindowsIdentity.GetCurrent())
        {
            if (!me.IsSystem)
            {
                Directory.CreateDirectory(path); // run by hand, while developing
                return;
            }
        }

        var folder = new DirectoryInfo(path);
        if (folder.Exists && folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) folder.Delete(); // the link only
        else if (folder.Exists && !IsTrusted(folder.GetAccessControl(AccessControlSections.Owner)))
            Directory.Move(path, $"{path}.{Guid.NewGuid():N}.old");

        folder = new DirectoryInfo(path);
        if (!folder.Exists) folder.Create(OnlyAdministrators());

        // Looked at again: somebody may have been faster.
        folder.Refresh();
        if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint) || !IsTrusted(folder.GetAccessControl(AccessControlSections.Owner)))
            throw new InvalidOperationException("The data folder belongs to somebody else.");
        folder.SetAccessControl(OnlyAdministrators());

        foreach (var file in folder.GetFiles())
        {
            if (file.Attributes.HasFlag(FileAttributes.ReparsePoint) || !IsTrusted(file.GetAccessControl(AccessControlSections.Owner)))
                file.Delete();
        }
    }

    private static bool IsTrusted(FileSystemSecurity security) =>
        security.GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier owner
        && (owner.IsWellKnown(WellKnownSidType.LocalSystemSid) || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid));

    private static DirectorySecurity OnlyAdministrators()
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var who in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
        {
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(who, null), FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
        }
        return security;
    }
}
