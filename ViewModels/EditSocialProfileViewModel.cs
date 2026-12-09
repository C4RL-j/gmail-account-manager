using System.ComponentModel;
using System.Windows.Media;
using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class EditSocialProfileViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _store;
    private readonly SocialProfile _original;
    private readonly IAccountDialogService _dialogs;
    private string? _selectedPlatform;
    private string _profileName;
    private string _profileUrl;
    private string _username;
    private string _notes;
    private string? _selectedPicture;
    private bool _removePicture;
    private ImageSource? _previewImage;
    private bool _isSaving;
    private string _saveError = string.Empty;

    public EditSocialProfileViewModel(AccountStore store, SocialProfile profile, IAccountDialogService dialogs)
    {
        _store = store;
        _original = profile;
        _dialogs = dialogs;
        _selectedPlatform = profile.Platform;
        _profileName = profile.ProfileName;
        _profileUrl = profile.ProfileUrl;
        _username = profile.Username ?? string.Empty;
        _notes = profile.Notes ?? string.Empty;
        if (profile.AvatarPath is not null)
        {
            try { _previewImage = store.Socials.Avatars.LoadPreview(profile.AvatarPath); }
            catch (AccountRepositoryException) { /* Unreadable saved pictures use the platform fallback. */ }
        }
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => CanEdit && _store.Socials.CanAddProfile && InputError() is null);
        ChoosePictureCommand = new RelayCommand(ChoosePicture, () => CanEdit);
        RemovePictureCommand = new RelayCommand(RemovePicture, () => CanEdit && HasPicture);
        store.Socials.PropertyChanged += StateChanged;
    }

    public event EventHandler? Saved;
    public IReadOnlyList<string> Platforms => SocialProfileInputValidation.Platforms;
    public string? SelectedPlatform { get => _selectedPlatform; set { if (SetProperty(ref _selectedPlatform, value)) { OnPropertyChanged(nameof(IconKey)); Edited(); } } }
    public string ProfileName { get => _profileName; set { if (SetProperty(ref _profileName, value)) Edited(); } }
    public string ProfileUrl { get => _profileUrl; set { if (SetProperty(ref _profileUrl, value)) Edited(); } }
    public string Username { get => _username; set { if (SetProperty(ref _username, value)) Edited(); } }
    public string Notes { get => _notes; set { if (SetProperty(ref _notes, value)) Edited(); } }
    public ImageSource? PreviewImage => _previewImage;
    public string IconKey => SocialProfilePresentation.IconKey(SelectedPlatform);
    public bool HasPicture => !_removePicture && (_selectedPicture is not null || _original.AvatarPath is not null);
    public bool IsSaving => _isSaving;
    public bool CanEdit => !IsSaving;
    public bool CanClose => !IsSaving;
    public string SaveButtonText => IsSaving ? "Saving…" : "Save Changes";
    public string ValidationMessage => _saveError.Length > 0 ? _saveError : InputError() ?? string.Empty;
    public bool HasValidationMessage => ValidationMessage.Length > 0;
    public AsyncRelayCommand SaveCommand { get; }
    public RelayCommand ChoosePictureCommand { get; }
    public RelayCommand RemovePictureCommand { get; }

    private string? InputError()
    {
        var current = _store.Socials.Find(_original.Id);
        if (current is null) return "This local social profile is no longer available.";
        if (SocialProfileInputValidation.NormalizePlatform(SelectedPlatform) is null) return "Choose a supported platform.";
        if (string.IsNullOrWhiteSpace(ProfileName)) return "Enter a profile name.";
        var urlError = SocialProfileInputValidation.ValidateUrl(ProfileUrl);
        if (urlError is not null) return urlError;
        return _store.Socials.ContainsDuplicate(current.GoogleAccountId, SelectedPlatform!, ProfileUrl, _original.Id)
            ? "This platform and profile URL are already linked to the Google account." : null;
    }

    private void ChoosePicture()
    {
        var path = _dialogs.SelectAvatarFile();
        if (path is null) return;
        try
        {
            var preview = _store.Socials.Avatars.LoadPreview(path);
            _selectedPicture = path;
            _removePicture = false;
            _previewImage = preview;
            _saveError = string.Empty;
            NotifyPicture();
        }
        catch (AccountRepositoryException exception) { _saveError = exception.Message; }
        NotifyValidation();
    }

    private void RemovePicture()
    {
        _selectedPicture = null;
        _removePicture = true;
        _previewImage = null;
        _saveError = string.Empty;
        NotifyPicture();
        NotifyValidation();
    }

    private void NotifyPicture()
    {
        OnPropertyChanged(nameof(PreviewImage));
        OnPropertyChanged(nameof(HasPicture));
        RemovePictureCommand.NotifyCanExecuteChanged();
    }

    private async Task SaveAsync()
    {
        _isSaving = true;
        _saveError = string.Empty;
        NotifySaving();
        var saved = false;
        try
        {
            await _store.Socials.UpdateAsync(_original.Id, SelectedPlatform!, ProfileName, ProfileUrl,
                Username, Notes, _selectedPicture, _removePicture);
            saved = true;
        }
        catch (AccountRepositoryException exception) { _saveError = exception.Message; }
        finally { _isSaving = false; NotifySaving(); NotifyValidation(); }
        if (saved) Saved?.Invoke(this, EventArgs.Empty);
    }

    private void Edited() { _saveError = string.Empty; NotifyValidation(); }
    private void StateChanged(object? sender, PropertyChangedEventArgs e) => NotifyValidation();
    private void NotifyValidation()
    {
        OnPropertyChanged(nameof(ValidationMessage));
        OnPropertyChanged(nameof(HasValidationMessage));
        SaveCommand.NotifyCanExecuteChanged();
    }
    private void NotifySaving()
    {
        foreach (var name in new[] { nameof(IsSaving), nameof(CanEdit), nameof(CanClose), nameof(SaveButtonText) }) OnPropertyChanged(name);
        SaveCommand.NotifyCanExecuteChanged();
        ChoosePictureCommand.NotifyCanExecuteChanged();
        RemovePictureCommand.NotifyCanExecuteChanged();
    }
    public void Dispose() => _store.Socials.PropertyChanged -= StateChanged;
}
