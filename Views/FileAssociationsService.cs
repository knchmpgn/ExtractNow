using ExtractNow.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.IO;
using Microsoft.Win32;
using System.Diagnostics;

namespace ExtractNow.Views
{
    public class FileAssociationsService
    {
        public FileAssociationsService()
        {
        }

        public HashSet<string> GetCurrentlyAssociatedExtensions()
        {
            var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                // Get all currently associated archive extensions by checking the registry
                foreach (var ext in new[] { ".zip", ".7z", ".rar", ".tar", ".gz", ".bz2", ".xz", ".z", ".zst",
                                              ".cab", ".iso", ".wim", ".arj", ".lzh", ".lha", ".tgz", ".tbz2",
                                              ".txz", ".lz", ".lzma", ".dmg", ".deb", ".rpm", ".sqfs", ".vhd",
                                              ".vhdx", ".apfs", ".hfs", ".hfsx", ".fat", ".ntfs", ".xar",
                                              ".cpio", ".001" })
                {
                    var progId = GetProgIdForExtension(ext);
                    var userChoiceProgId = GetUserChoiceProgId(ext);
                    var defaultProgId = GetDefaultProgId(ext);

                    // Check if ExtractNow is registered as the default or open-with handler
                    bool isRegistered = IsExtractNowRegisteredForExtension(ext, progId, userChoiceProgId, defaultProgId);
                    
                    if (isRegistered)
                    {
                        extensions.Add(ext);
                    }
                }
            }
            catch (Exception ex)
            {
                // If we can't read the registry, return empty set
                // This might happen in environments without proper permissions
                System.Diagnostics.Debug.WriteLine($"Error reading file associations: {ex.Message}");
            }

            return extensions;
        }

        private string GetProgIdForExtension(string extension)
        {
            if (!extension.StartsWith('.')) extension = "." + extension;
            return $"ExtractNow{extension.Replace('.', '_')}";
        }

        private string GetUserChoiceProgId(string extension)
        {
            if (!extension.StartsWith('.')) extension = "." + extension;
            try
            {
                using (var uc = Registry.CurrentUser.OpenSubKey($"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FileExts\\{extension}\\UserChoice"))
                {
                    if (uc != null)
                    {
                        return uc.GetValue("ProgId") as string ?? string.Empty;
                    }
                }
            }
            catch { }
            return string.Empty;
        }

        private string GetDefaultProgId(string extension)
        {
            if (!extension.StartsWith('.')) extension = "." + extension;
            try
            {
                using (var dotExt = Registry.CurrentUser.OpenSubKey($"Software\\Classes\\{extension}"))
                {
                    if (dotExt != null)
                    {
                        return dotExt.GetValue(null) as string ?? string.Empty;
                    }
                }
            }
            catch { }
            return string.Empty;
        }

        private bool IsExtractNowRegisteredForExtension(string extension, string progId, string userChoiceProgId, string defaultProgId)
        {
            if (!extension.StartsWith('.')) extension = "." + extension;
            
            // Check if we are the default handler
            bool weAreDefault = string.Equals(userChoiceProgId, progId, StringComparison.OrdinalIgnoreCase)
                                || (string.IsNullOrEmpty(userChoiceProgId) && string.Equals(defaultProgId, progId, StringComparison.OrdinalIgnoreCase));

            // Check if we're in OpenWithProgids
            bool inOpenWith = false;
            try
            {
                using (var ext = Registry.CurrentUser.OpenSubKey($"Software\\Classes\\{extension}\\OpenWithProgids"))
                {
                    if (ext != null)
                    {
                        foreach (var name in ext.GetValueNames())
                        {
                            if (string.Equals(name, progId, StringComparison.Ordinal))
                            {
                                inOpenWith = true;
                                break;
                            }
                        }
                    }
                }
            }
            catch { }

            return weAreDefault || inOpenWith;
        }

        private bool IsExtractNowTheOnlyRegisteredHandler(string extension, string progId)
        {
            try
            {
                // Get all ProgIds registered for this extension
                var allProgIds = new List<string>();

                // Check UserChoice
                string userChoiceProgId = GetUserChoiceProgId(extension);
                if (!string.IsNullOrEmpty(userChoiceProgId))
                {
                    allProgIds.Add(userChoiceProgId);
                }

                // Check default ProgId
                string defaultProgId = GetDefaultProgId(extension);
                if (!string.IsNullOrEmpty(defaultProgId))
                {
                    allProgIds.Add(defaultProgId);
                }

                // Check OpenWithProgids
                using (var openWith = Registry.CurrentUser.OpenSubKey($"Software\\Classes\\{extension}\\OpenWithProgids"))
                {
                    if (openWith != null)
                    {
                        foreach (var name in openWith.GetValueNames())
                        {
                            allProgIds.Add(name);
                        }
                    }
                }

                // Remove duplicates
                allProgIds = allProgIds.Distinct().ToList();

                // Check if ExtractNow is one of the registered handlers
                bool extractNowRegistered = allProgIds.Any(p => string.Equals(p, progId, StringComparison.OrdinalIgnoreCase));

                // If there are other ProgIds registered besides ExtractNow, return false
                if (allProgIds.Count > 1)
                {
                    var otherProgIds = allProgIds.Where(p => !string.Equals(p, progId, StringComparison.OrdinalIgnoreCase)).ToList();
                    // Allow other ProgIds if they are not from this application (don't want to assume too much)
                    // For safety, we'll assume ExtractNow should be the only handler for these extensions
                    return false;
                }

                return extractNowRegistered;
            }
            catch { return false; }
        }

        public FileAssociations.RegistrationResult SetAsDefaultHandler(string extension)
        {
            // Use the existing FileAssociations.SetAsDefaultHandler method
            return FileAssociations.SetAsDefaultHandler(extension);
        }

        public int CleanupAssociationRegistryEntries()
        {
            // Use the existing FileAssociations.CleanupAssociationRegistryEntries method
            return FileAssociations.CleanupAssociationRegistryEntries();
        }
    }
}