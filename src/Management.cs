using System.Windows;
using System.Windows.Controls;

namespace MuTing;

public partial class MainWindow
{
    public static readonly DependencyProperty IsManagingProperty = DependencyProperty.Register(
        nameof(IsManaging), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));

    public bool IsManaging
    {
        get => (bool)GetValue(IsManagingProperty);
        private set => SetValue(IsManagingProperty, value);
    }

    List<Track> ManagedSelection() => visible.Where(t => t.Selected).ToList();

    void ToggleManagement(object sender, RoutedEventArgs e)
    {
        if (IsManaging) EndManagement();
        else if (tab is 0 or 1 || tab == CustomIndex && !AtCustomRoot) BeginManagement();
    }

    void BeginManagement()
    {
        IsManaging = true;
        foreach (var track in visible) track.Selected = false;
        UpdateManagementUi();
    }

    void EndManagement()
    {
        foreach (var track in visible) track.Selected = false;
        IsManaging = false;
        UpdateManagementUi();
    }

    void SelectionClicked(object sender, RoutedEventArgs e)
    {
        UpdateManagementUi();
        e.Handled = true;
    }

    void SelectAllManaged(object sender, RoutedEventArgs e)
    {
        foreach (var track in visible) track.Selected = true;
        UpdateManagementUi();
    }

    void ClearManagedSelection(object sender, RoutedEventArgs e)
    {
        foreach (var track in visible) track.Selected = false;
        UpdateManagementUi();
    }

    void UpdateManagementUi()
    {
        if (ManagePanel == null) return;
        var eligible = tab is 0 or 1 || tab == CustomIndex && !AtCustomRoot;
        ManageButton.Visibility = eligible && !IsManaging ? Visibility.Visible : Visibility.Collapsed;
        ManagePanel.Visibility = eligible && IsManaging ? Visibility.Visible : Visibility.Collapsed;
        BrowseHeader.Visibility = ListSummary.Visibility = IsManaging ? Visibility.Collapsed : Visibility.Visible;
        PlayAll.Visibility = AtCustomRoot ? Visibility.Collapsed : Visibility.Visible;
        PlayAll.IsEnabled = visible.Count > 0;
        CreatePlaylistButton.Visibility = AtCustomRoot && !IsManaging ? Visibility.Visible : Visibility.Collapsed;
        var count = ManagedSelection().Count;
        SelectedSummary.Text = Tr("Selected", count);
        ManageDelete.IsEnabled = count > 0;
        ManageFavorite.IsEnabled = count > 0;
        ManageAdd.IsEnabled = count > 0;
        ManageSelectAll.IsEnabled = visible.Count > 0 && count < visible.Count;
        ManageClear.IsEnabled = count > 0;
    }

    void ManageFavoriteSongs(object sender, RoutedEventArgs e)
    {
        var selected = ManagedSelection();
        if (selected.Count == 0) { Notice(Tr("SelectFirst")); return; }
        foreach (var track in selected.Where(t => !t.Liked))
        {
            track.Liked = true;
            favorites.Add(track);
        }
        if (queueTab == 1)
            foreach (var track in selected)
                if (track.Liked && !queue.Contains(track)) queue.Add(track);
        Save();
        EndManagement();
        Refresh();
        Notice(Tr("AddedFavorites", selected.Count));
    }

    void ManageDeleteSongs(object sender, RoutedEventArgs e)
    {
        var selected = ManagedSelection();
        if (selected.Count == 0) { Notice(Tr("SelectFirst")); return; }
        if (!Confirm(Tr("RemoveConfirm", selected.Count), Tr("RemoveTitle"))) return;
        EndManagement();
        if (tab == CustomIndex) RemoveFromPlaylist(selected);
        else Remove(selected, tab);
    }

    void ManageAddSongs(object sender, RoutedEventArgs e)
    {
        var selected = ManagedSelection();
        if (selected.Count == 0) { Notice(Tr("SelectFirst")); return; }
        ShowAddSelectedToPlaylistMenu((FrameworkElement)sender, selected);
    }

    void ShowAddSelectedToPlaylistMenu(FrameworkElement owner, IReadOnlyList<Track> tracks)
    {
        var menu = new ContextMenu { PlacementTarget = owner, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var playlist in playlists)
        {
            var item = new MenuItem
            {
                Header = playlist.Name,
                IsEnabled = tracks.Any(track => !playlist.Files.Contains(track.Key, StringComparer.OrdinalIgnoreCase))
            };
            item.Click += (_, _) =>
            {
                var added = 0;
                foreach (var track in tracks)
                    if (!playlist.Files.Contains(track.Key, StringComparer.OrdinalIgnoreCase))
                    {
                        playlist.Files.Add(track.Key);
                        added++;
                    }
                Save();
                EndManagement();
                Refresh();
                Notice(added == 0 ? Tr("AlreadyInList") : Tr("BulkAdded", playlist.Name, added));
            };
            menu.Items.Add(item);
        }
        if (playlists.Count != 0) menu.Items.Add(new Separator());
        var create = new MenuItem { Header = Tr("BulkNew") };
        create.Click += (_, _) => CreatePlaylistForTracks(tracks);
        menu.Items.Add(create);
        menu.IsOpen = true;
    }
}
