namespace Hashkeeper.Tray.Services.Entries;

/// <summary>Opens the windows that show or edit entries.</summary>
/// <remarks>
/// While the vault is locked, both methods show the create or unlock window instead.
/// Keeps view models free of WPF window types, so they can be unit-tested.
/// </remarks>
public interface IEntryWindowService
{
    /// <summary>Shows Quick Add (HK-43), optionally with the name already filled in.</summary>
    void ShowQuickAdd(string? name = null);

    /// <summary>Shows the Vault Manager (HK-45), optionally with one entry selected.</summary>
    void ShowVaultManager(Guid? entryId = null);
}
