using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MessagePack;
using NexLock.Shared.IPC;
using NexLock.UI.Infrastructure;

namespace NexLock.UI.ViewModels;

/// <summary>
/// ViewModel for the Website Blocking management page.
///
/// Rule types exposed to the UI (int values map to BlockRuleType enum in Domain):
///   0 = ProcessName  — not used for website rules
///   1 = Domain       — exact domain + subdomains (e.g. "facebook.com")
///   2 = Website      — exact URL match
///   3 = Keyword      — URL contains keyword
///   4 = Wildcard     — glob pattern (e.g. "*.social.*")
///   5 = Regex        — full regular expression
///   6 = Category     — built-in category membership
///
/// For the Add form we expose Domain (1), Keyword (3), and Wildcard (4) which
/// covers 95% of user needs.  Advanced users wanting Regex or Website can be
/// added in a later UI iteration.
///
/// Thread safety: all mutations happen on the UI thread via IpcClient async methods.
/// </summary>
public sealed partial class WebsiteBlockingViewModel : ObservableObject
{
    private readonly IpcClient _ipc;

    // ── Rule list ─────────────────────────────────────────────────────────────

    [ObservableProperty]
    private ObservableCollection<WebsiteRuleIpcDto> _rules = [];

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    // ── Add rule form fields ──────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddRuleCommand))]
    private string _newRuleName = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddRuleCommand))]
    private string _newPattern = string.Empty;

    /// <summary>
    /// 1 = Domain, 3 = Keyword, 4 = Wildcard.
    /// Bound to a ComboBox; default is Domain.
    /// </summary>
    [ObservableProperty]
    private int _newRuleType = 1;

    /// <summary>
    /// When true the rule is a whitelist (allow) rule.
    /// </summary>
    [ObservableProperty]
    private bool _newIsAllowRule;

    // ── Rule type display items (for ComboBox) ────────────────────────────────

    public IReadOnlyList<RuleTypeItem> RuleTypes { get; } =
    [
        new(1, "Domain   (facebook.com + subdomains)"),
        new(3, "Keyword  (URL contains text)"),
        new(4, "Wildcard (*.social.*)"),
        new(5, "Regex    (advanced)"),
        new(2, "URL      (exact match)")
    ];

    public WebsiteBlockingViewModel(IpcClient ipc)
    {
        _ipc = ipc;
    }

    // ── Commands ─────────────────────────────────────────────────────────────

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsLoading = true;
        StatusMessage = string.Empty;
        try
        {
            var response = await _ipc.GetWebsiteRulesAsync();
            if (!response.Success || response.Payload == null)
            {
                StatusMessage = response.ErrorMessage ?? "Failed to load rules.";
                return;
            }

            var dtos = MessagePackSerializer.Deserialize<List<WebsiteRuleIpcDto>>(response.Payload);
            Rules = new ObservableCollection<WebsiteRuleIpcDto>(dtos ?? []);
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
            var request = new AddWebsiteRuleIpcRequest
            {
                Name        = NewRuleName.Trim(),
                Pattern     = NewPattern.Trim(),
                RuleType    = NewRuleType,
                IsAllowRule = NewIsAllowRule
            };

            var response = await _ipc.AddWebsiteRuleAsync(request);
            if (!response.Success)
            {
                StatusMessage = response.ErrorMessage ?? "Failed to add rule.";
                return;
            }

            NewRuleName    = string.Empty;
            NewPattern     = string.Empty;
            NewRuleType    = 1;
            NewIsAllowRule = false;
            StatusMessage  = "Rule added successfully.";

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
            var response = await _ipc.DeleteWebsiteRuleAsync(ruleId);
            StatusMessage = response.Success
                ? "Rule deleted."
                : (response.ErrorMessage ?? "Delete failed.");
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
    private async Task ToggleRuleAsync(WebsiteRuleIpcDto rule)
    {
        // Status == 0 means Active; anything else means disabled
        var enable = rule.Status != 0;
        IsLoading = true;
        try
        {
            var response = await _ipc.ToggleWebsiteRuleAsync(rule.Id, enable);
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
        !string.IsNullOrWhiteSpace(NewPattern) &&
        !IsLoading;
}

/// <summary>
/// Display item for the rule type ComboBox.
/// </summary>
public sealed record RuleTypeItem(int Value, string Label);
