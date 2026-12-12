namespace BotManager.Models;

public enum AutoScheduleControlKind
{
    CheckBox,
    RadioButton,
    ComboBox,
    Edit,
    Button
}

public sealed record AutoScheduleControlSnapshot(
    string Id,
    AutoScheduleControlKind Kind,
    string DisplayText,
    string NormalizedText,
    string PrefixLabel,
    string AutomationId,
    int OrdinalWithinKind,
    double RelX,
    double RelY,
    double Width,
    double Height,
    bool IsChecked,
    string TextValue,
    List<string> ComboItems);

public sealed record AutoScheduleTextLine(
    string Text,
    double RelX,
    double RelY,
    bool IsBlue);

public sealed record AutoScheduleSubTabSnapshot(
    int TabIndex,
    string TabTitle,
    List<AutoScheduleControlSnapshot> Controls,
    List<AutoScheduleTextLine> Notes,
    string? Error);

public sealed record AutoScheduleFullSnapshot(
    bool Success,
    List<AutoScheduleSubTabSnapshot> Tabs,
    string? Error);

public sealed record AutoScheduleActionSpec(
    AutoScheduleControlKind Kind,
    string DisplayText,
    string NormalizedText,
    string AutomationId,
    int OrdinalWithinKind,
    bool? TargetChecked,
    string? TargetText,
    bool TriggerButton);

public sealed record AutoScheduleTabSyncSpec(
    string TabTitle,
    List<AutoScheduleActionSpec> Actions);

public sealed record AutoScheduleSyncWindowResult(
    bool Success,
    int AccountsSynced,
    int AppliedCount,
    int MismatchCount,
    string? Error);
