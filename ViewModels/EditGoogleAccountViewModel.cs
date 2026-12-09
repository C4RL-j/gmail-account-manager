using GoogleAccountManager.Models;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.ViewModels;

public sealed class EditGoogleAccountViewModel : AddGoogleAccountViewModel
{
    private readonly GoogleAccount _original;
    private readonly IAccountDialogService _dialogs;
    private string? _selectedPicture;
    private bool _removePicture;

    public EditGoogleAccountViewModel(AccountStore store, GoogleAccount account, IAccountDialogService dialogs)
        : base(store, account)
    {
        _original = account;
        _dialogs = dialogs;
        SelectPictureCommand = new RelayCommand(SelectPicture, () => CanEdit);
        RemovePictureCommand = new RelayCommand(RemovePicture, () => CanEdit && HasPicture);
    }

    public RelayCommand SelectPictureCommand { get; }
    public RelayCommand RemovePictureCommand { get; }
    public string? PreviewAvatarPath => _removePicture ? null : _selectedPicture ?? _original.AvatarPath;
    public string PreviewInitials => new GoogleAccount(_original.Id, Email, DisplayName, null, _original.CreatedAtUtc).Initials;
    public bool HasPicture => !string.IsNullOrEmpty(PreviewAvatarPath);

    private void SelectPicture()
    {
        var selected = _dialogs.SelectAvatarFile();
        if (selected is null) return;
        try
        {
            _ = Store.Avatars.LoadPreview(selected);
            _selectedPicture = selected;
            _removePicture = false;
            SetEditorError(string.Empty);
            NotifyPicture();
        }
        catch (AccountRepositoryException exception) { SetEditorError(exception.Message); }
    }

    private void RemovePicture()
    {
        _selectedPicture = null;
        _removePicture = true;
        SetEditorError(string.Empty);
        NotifyPicture();
    }

    private void NotifyPicture()
    {
        OnPropertyChanged(nameof(PreviewAvatarPath));
        OnPropertyChanged(nameof(HasPicture));
        RemovePictureCommand.NotifyCanExecuteChanged();
    }

    protected override void EditorChanged() => OnPropertyChanged(nameof(PreviewInitials));
    protected override void EditorStateChanged()
    {
        SelectPictureCommand.NotifyCanExecuteChanged();
        RemovePictureCommand.NotifyCanExecuteChanged();
    }
    protected override Task PersistAsync() => Store.UpdateAsync(_original.Id, Email, DisplayName, Notes, _selectedPicture, _removePicture);
}
