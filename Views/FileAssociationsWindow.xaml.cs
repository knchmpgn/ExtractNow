using ExtractNow.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WpfControls = System.Windows.Controls;

namespace ExtractNow.Views
{
    public partial class FileAssociationsWindow : Window
    {
        private readonly FileAssociationsService _fileAssociationsService;
        private Dictionary<string, WpfControls.CheckBox> _extensionCheckboxes = new();
        private HashSet<string> _currentlyAssociatedExtensions;

        public FileAssociationsWindow()
        {
            InitializeComponent();
            _fileAssociationsService = new FileAssociationsService();
            _currentlyAssociatedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            LoadCurrentlyAssociatedExtensions();
            PopulateFileTypeCheckboxes();
        }

        private void LoadCurrentlyAssociatedExtensions()
        {
            try
            {
                _currentlyAssociatedExtensions = _fileAssociationsService.GetCurrentlyAssociatedExtensions();
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(this,
                    $"Failed to load current file associations: {ex.Message}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void PopulateFileTypeCheckboxes()
        {
            var stackPanel = (StackPanel)this.FindName("fileTypesStackPanel");
            if (stackPanel == null) return;

            // Define the file types to display with friendly names and descriptions
            var fileTypes = new List<(string Extension, string DisplayName, string Description)>
            {
                // Common archive formats
                (".zip", "ZIP Archive", "Compressed ZIP file"),
                (".7z", "7-Zip Archive", "Compressed 7Z file"),
                (".rar", "RAR Archive", "Compressed RAR file"),
                (".tar", "TAR Archive", "Unix tar archive"),
                (".gz", "GZIP Archive", "Gzip compressed file"),
                (".bz2", "BZ2 Archive", "Bzip2 compressed file"),
                (".xz", "XZ Archive", "XZ compressed file"),
                (".z", "Compressed Archive", "Unix compress file"),
                (".zst", "ZST Archive", "Zstandard compressed file"),
                
                // Additional formats
                (".cab", "CAB Archive", "Windows Cabinet file"),
                (".iso", "ISO Image", "Disc image file"),
                (".wim", "WIM Image", "Windows Imaging Format"),
                (".arj", "ARJ Archive", "ARJ compressed file"),
                (".lzh", "LZH Archive", "LHARC compressed file"),
                (".lha", "LHA Archive", "LHa compressed file"),
                (".tgz", "Gzipped Tar", "Tar.gz archive"),
                (".tbz2", "Bzipped Tar", "Tar.bz2 archive"),
                (".txz", "XZ Tar", "Tar.xz archive"),
                (".lz", "Lzip", "Lzip compressed file"),
                (".lzma", "Lzip LZMA", "Lzip LZMA compressed file"),
                
                // System and filesystem images
                (".dmg", "DMG Image", "macOS disk image"),
                (".deb", "DEB Package", "Debian Linux package"),
                (".rpm", "RPM Package", "RPM Linux package"),
                (".sqfs", "SQFS Image", "Squashfs compressed filesystem"),
                (".vhd", "VHD Image", "Virtual hard disk image"),
                (".vhdx", "VHDX Image", "Enhanced virtual hard disk image"),
                (".apfs", "APFS Image", "Apple File System image"),
                (".hfs", "HFS Image", "Hierarchical File System image"),
                (".hfsx", "HFSX Image", "HFSX volume image"),
                (".fat", "FAT Image", "FAT filesystem image"),
                (".ntfs", "NTFS Image", "NTFS filesystem image"),
                (".xar", "XAR Archive", "eXtensible Archive"),
                (".cpio", "CPIO Archive", "CPIO archive"),
                (".001", "Split Archive", "Split archive part 1")
            };

            foreach (var (extension, displayName, description) in fileTypes)
            {
                var checkBox = new WpfControls.CheckBox
                {
                    Content = $"  {displayName}",
                    ToolTip = $"Extension: {extension}\n{description}",
                    IsChecked = _currentlyAssociatedExtensions.Contains(extension),
                    Margin = new Thickness(0, 0, 0, 6),
                    Style = (System.Windows.Style)System.Windows.Application.Current.FindResource("ModernCheckBox")
                };

                checkBox.Checked += ExtensionCheckBox_CheckedChanged;
                checkBox.Unchecked += ExtensionCheckBox_CheckedChanged;

                _extensionCheckboxes[extension] = checkBox;
                stackPanel.Children.Add(checkBox);
            }
        }

        private void ExtensionCheckBox_CheckedChanged(object sender, RoutedEventArgs e)
        {
            // Enable/disable Apply button based on changes
            var applyButton = this.FindName("applyButton") as WpfControls.Button;
            if (applyButton != null)
            {
                // Check if any checkbox state has changed from initial
                bool hasChanges = _extensionCheckboxes.Any(kvp =>
                    kvp.Value.IsChecked.HasValue &&
                    kvp.Value.IsChecked.Value != _currentlyAssociatedExtensions.Contains(kvp.Key)
                );

                applyButton.IsEnabled = hasChanges;
            }
        }

        private void Apply_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var changes = new Dictionary<string, bool>();

                // Determine which extensions to associate (those with checked checkboxes)
                var extensionsToAssociate = _extensionCheckboxes
                    .Where(kvp => kvp.Value.IsChecked == true)
                    .Select(kvp => kvp.Key)
                    .ToList();

                // Get currently associated extensions
                var currentlyAssociated = _fileAssociationsService.GetCurrentlyAssociatedExtensions();

                // Find extensions to remove (currently associated but now unchecked)
                var extensionsToRemove = currentlyAssociated
                    .Where(ext => !_extensionCheckboxes.ContainsKey(ext) ||
                                  !_extensionCheckboxes[ext].IsChecked == true)
                    .ToList();

                // Apply associations
                var results = new List<string>();

                // Register extensions to be associated
                foreach (var extension in extensionsToAssociate)
                {
                    var result = _fileAssociationsService.SetAsDefaultHandler(extension);
                    if (result.State == FileAssociations.RegistrationState.Success)
                    {
                        results.Add($"✅ {extension} - Successfully registered as default handler");
                    }
                    else if (result.State == FileAssociations.RegistrationState.AlreadyAssociated)
                    {
                        results.Add($"ℹ️ {extension} - Already associated");
                    }
                    else
                                       {
                        results.Add($"❌ {extension} - Failed: {result.Error}");
                    }
                }

                // Remove extensions that should no longer be associated
                foreach (var extension in extensionsToRemove)
                {
                    try
                    {
                        _fileAssociationsService.CleanupAssociationRegistryEntries();
                        results.Add($"🗑️ {extension} - Association removed");
                    }
                    catch (Exception ex)
                    {
                        results.Add($"⚠️ {extension} - Failed to remove: {ex.Message}");
                    }
                }

                // Show summary of changes
                var summary = string.Join("\n", results);
                System.Windows.MessageBox.Show(this, summary, "File Association Results", MessageBoxButton.OK, MessageBoxImage.Information);

                // Reload current associations to update UI
                LoadCurrentlyAssociatedExtensions();
                UpdateCheckboxStates();

                // Disable Apply button after successful changes
                var applyButton = this.FindName("applyButton") as WpfControls.Button;
                if (applyButton != null)
                {
                    applyButton.IsEnabled = false;
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(this,
                    $"Failed to apply file associations: {ex.Message}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void UpdateCheckboxStates()
        {
            foreach (var kvp in _extensionCheckboxes)
            {
                kvp.Value.IsChecked = _currentlyAssociatedExtensions.Contains(kvp.Key);
            }
        }

        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            // Reset to the original set of extensions that ExtractNow supports
            var defaultExtensions = new[]
            {
                ".zip", ".7z", ".rar", ".tar", ".gz", ".bz2", ".xz", ".z", ".zst",
                ".cab", ".iso", ".wim", ".arj", ".lzh", ".lha", ".tgz", ".tbz2",
                ".txz", ".lz", ".lzma", ".dmg", ".deb", ".rpm", ".sqfs", ".vhd",
                ".vhdx", ".apfs", ".hfs", ".hfsx", ".fat", ".ntfs", ".xar",
                ".cpio", ".001"
            };

            // Check all default extensions
            foreach (var extension in defaultExtensions)
            {
                if (_extensionCheckboxes.ContainsKey(extension))
                {
                    _extensionCheckboxes[extension].IsChecked = true;
                }
            }

            // Enable Apply button since changes were made
            var applyButton = this.FindName("applyButton") as WpfControls.Button;
            if (applyButton != null)
            {
                applyButton.IsEnabled = true;
            }

            System.Windows.MessageBox.Show(this,
                "All supported archive types have been selected for association.\n\n" +
                "Note: Windows will prompt for user confirmation when associations are applied.",
                "Reset to Default",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}