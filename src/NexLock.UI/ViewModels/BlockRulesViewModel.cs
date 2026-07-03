using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MessagePack;
using NexLock.Shared.IPC;
using NexLock.UI.Infrastructure;

namespace NexLock.UI.ViewModels;

/// <summary>
/// ViewModel for the Block Rules management page.
///
/// Talks to the Service via IpcClient for all mutations.
/// Reads the current rule list on load and after each change.
/// </summary>
public sealed partial class BlockRulesViewModel : ObservableObject
{
    private readonly IpcClient _ipc;

    [ObservableProperty]
    private ObservableCollection<BlockRuleIpcDto> _rules = [];

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    // ── New rule form fields ──────────────────────────────────────────────────
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddRuleCommand))]
    private string _newRuleName = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddRuleCommand))]
    private string _newProcessName = string.Empty;

    [ObservableProperty]
    private string _newExecutablePath = string.Empty;

    public BlockRulesViewModel(IpcClient ipc)
    {
        _ipc = ipc;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsLoading = true;
        StatusMessage = string.Empty;
        try
        {
            var response = await _ipc.GetBlockRulesAsync();
            if (!response.Success || response.Payload == null)
            {
                StatusMessage = response.ErrorMessage ?? "Failed to load rules.";
                return;
            }

            var dtos = MessagePackSerializer.Deserialize<List<BlockRuleIpcDto>>(response.Payload);
            Rules = new ObservableCollection<BlockRuleIpcDto>(dtos ?? []);
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanAddRule))]
    private async Task AddRuleAsync()
    {
        IsLoading = true;
        StatusMessage = string.Empty;
        try
        {
            var request = new AddAppBlockRuleIpcRequest
            {
                Name = NewRuleName.Trim(),
                ProcessName = NewProcessName.Trim().ToLowerInvariant(),
                ExecutablePath = string.IsNullOrWhiteSpace(NewExecutablePath)
                    ? null
                    : NewExecutablePath.Trim()
            };

            var response = await _ipc.AddBlockRuleAsync(request);
            if (!response.Success)
            {
                StatusMessage = response.ErrorMessage ?? "Failed to add rule.";
                return;
            }

            NewRuleName = string.Empty;
            NewProcessName = string.Empty;
            NewExecutablePath = string.Empty;
            StatusMessage = "Rule added successfully.";

            await LoadAsync();
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task DeleteRuleAsync(Guid ruleId)
    {
        IsLoading = true;
        try
        {
            var response = await _ipc.DeleteBlockRuleAsync(ruleId);
            StatusMessage = response.Success ? "Rule deleted." : (response.ErrorMessage ?? "Delete failed.");
            if (response.Success) await LoadAsync();
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task ToggleRuleAsync(BlockRuleIpcDto rule)
    {
        // Status == 0 means Active (from RuleStatus enum); anything else means disabled
        var enable = rule.Status != 0;
        IsLoading = true;
        try
        {
            var response = await _ipc.ToggleBlockRuleAsync(rule.Id, enable);
            StatusMessage = response.Success
                ? (enable ? "Rule enabled." : "Rule disabled.")
                : (response.ErrorMessage ?? "Toggle failed.");
            if (response.Success) await LoadAsync();
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private bool CanAddRule() =>
        !string.IsNullOrWhiteSpace(NewRuleName) &&
        !string.IsNullOrWhiteSpace(NewProcessName) &&
        !IsLoading;
}
