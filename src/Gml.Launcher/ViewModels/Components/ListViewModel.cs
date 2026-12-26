using System.Collections.Generic;
using System.Linq;
using System.Reactive.Subjects;
using Gml.Dto.Profile;
using Gml.Launcher.Assets.Resources;
using Gml.Launcher.ViewModels.Base;
using ReactiveUI;

namespace Gml.Launcher.ViewModels.Components;

public class ListViewModel : ViewModelBase
{
    internal readonly Subject<ProfileReadDto?> ProfileChanged = new();
    private ProfileReadDto? _selectedProfile;

    public IReadOnlyList<ProfileReadDto>? Profiles { get; private set; }
    public bool IsLoading { get; private set; } = true;
    public bool HasItems => Profiles is { Count: > 0 };
    public bool ShowList => IsLoading || HasItems;
    public bool HasSelectedItem => SelectedProfile != null;

    // A successful empty response is distinct from a missing response.
    public string? StatusMessage => ShowList ? null
        : Profiles is null ? Resources.ProfilesLoadFailed : Resources.NoAvailableProfiles;

    internal void SetProfiles(IReadOnlyList<ProfileReadDto>? profiles, string? preferredName = null)
    {
        Profiles = profiles;
        IsLoading = false;
        this.RaisePropertyChanged(nameof(Profiles));
        this.RaisePropertyChanged(nameof(IsLoading));
        this.RaisePropertyChanged(nameof(HasItems));
        this.RaisePropertyChanged(nameof(ShowList));
        this.RaisePropertyChanged(nameof(StatusMessage));

        SelectedProfile = profiles?.FirstOrDefault(p => p.Name == preferredName)
                          ?? profiles?.FirstOrDefault();
    }

    public ProfileReadDto? SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedProfile, value);
            this.RaisePropertyChanged(nameof(HasSelectedItem));

            ProfileChanged.OnNext(value);
        }
    }
}
