using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.EditorHost;

/// <summary>What was done, what is wrong, and what can be brought back. Works over the one Undo of the project; it keeps no history of its own to disagree with it.</summary>
public sealed class HistoryPanel : ContentControl
{
    private readonly EditorSession session;
    private readonly ListBox steps = new() { MaxHeight = 220 };
    private readonly StackPanel problems = new();
    private readonly StackPanel recovery = new();
    private readonly TextBlock slow = Ui.Label("", true, 11);
    private readonly TextBlock errors = Ui.Label("", true, 11);
    private bool filling;
    public HistoryPanel(EditorSession session)
    {
        this.session = session;
        System.Windows.Automation.AutomationProperties.SetName(steps, "История: шаги");
        var stack = new StackPanel();
        stack.Children.Add(Ui.Title("История действий"));
        stack.Children.Add(Ui.Label("Выбор строки отменяет всё после неё. Это та же история, что у Ctrl+Z.", true, 11));
        stack.Children.Add(steps);
        stack.Children.Add(Ui.Row(Ui.Button("↶ Отменить", session.Undo), Ui.Button("↷ Повторить", session.Redo)));
        stack.Children.Add(slow);
        stack.Children.Add(errors);
        stack.Children.Add(Ui.Title("Проверка проекта"));
        stack.Children.Add(Ui.Button("Проверить ссылки и правила", Check));
        stack.Children.Add(problems);
        stack.Children.Add(Ui.Title("Восстановление"));
        stack.Children.Add(Ui.Label("Снимки делаются сами и лежат рядом с проектом. Сам проект они не заменяют: восстановление создаёт новый проект.", true, 11));
        stack.Children.Add(recovery);
        Content = Ui.Scroll(stack);
        steps.SelectionChanged += (_, _) => { if (!filling && steps.SelectedItem is ListBoxItem { Tag: long revision }) Dispatcher.BeginInvoke(() => session.UndoBackTo(revision)); };
        session.HistoryChanged += Fill; session.ProjectChanged += Fill;
        // Reading copies from disk on every edit would make each edit slower for a panel nobody is looking at.
        IsVisibleChanged += (_, e) => { if ((bool)e.NewValue) { Fill(); BuildRecovery(); } };
        Fill();
    }
    private void Fill()
    {
        if (!IsVisible) return;
        filling = true; steps.Items.Clear();
        foreach (var step in Enumerable.Reverse(session.History))
            steps.Items.Add(new ListBoxItem { Content = $"r{step.Revision} · {step.Text}", Tag = step.Revision, Foreground = Ui.Text });
        filling = false;
        var worst = session.History.OrderByDescending(s => s.Milliseconds).FirstOrDefault();
        slow.Text = worst is null ? "" : $"Самое долгое действие: {worst.Text} — {worst.Milliseconds:0} мс.";
        errors.Text = session.Errors.Count == 0 ? "" : "Последние отказы:" + Environment.NewLine + string.Join(Environment.NewLine, session.Errors.TakeLast(5));
    }
    private void Check()
    {
        problems.Children.Clear();
        if (session.Project is not { } project) return;
        var found = GameplayRules.Diagnose(project);
        if (found.Errors.Count == 0 && found.Warnings.Count == 0) { problems.Children.Add(Ui.Label("Проблем не найдено.", true, 11)); return; }
        foreach (var (diagnostic, sign) in found.Errors.Select(d => (d, "⛔")).Concat(found.Warnings.Select(d => (d, "⚠"))))
        {
            var id = Regex.Match(diagnostic.Path, @"\[([^\]]+)\]").Groups[1].Value;
            var placement = project.Placements.FirstOrDefault(p => p.Id == id);
            problems.Children.Add(placement is null
                ? Ui.Label($"{sign} {diagnostic.Path}: {diagnostic.Message}", true, 11)
                : Ui.Button($"{sign} {diagnostic.Message}", () => { session.Select(placement.Id); session.FocusTarget("inspect", placement.Id); }, diagnostic.Path));
        }
    }
    private void BuildRecovery()
    {
        recovery.Children.Clear();
        foreach (var id in session.Repository.Damaged())
        {
            recovery.Children.Add(Ui.Label($"⛔ Проект не читается: {id}", true, 11));
            foreach (var point in session.Repository.Recoveries(id).Take(3))
                recovery.Children.Add(Ui.Button($"Восстановить как новый: {point.Name} r{point.Revision}", () => session.RestoreRecovery(id, point.File), point.Time.ToLocalTime().ToString("g")));
        }
        if (session.Project is not { } project) return;
        var points = session.Repository.Recoveries(project.Id);
        if (points.Count == 0) { recovery.Children.Add(Ui.Label("Снимков этого проекта пока нет.", true, 11)); return; }
        foreach (var point in points.Take(5))
            recovery.Children.Add(Ui.Button($"Снимок r{point.Revision}, объектов {point.Objects}: в новый проект", () => session.RestoreRecovery(project.Id, point.File), point.Time.ToLocalTime().ToString("g")));
    }
}
