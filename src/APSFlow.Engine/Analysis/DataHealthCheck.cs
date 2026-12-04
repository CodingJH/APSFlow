using APSFlow.Engine.Model;

namespace APSFlow.Engine.Analysis;

public enum IssueSeverity { Error, Warning, Info }

/// <summary>기준 정보 점검 결과 한 건.</summary>
/// <param name="Category">분류 (구조, 셋업, Q-time, 납기, 공정 시간, Capacity).</param>
/// <param name="Target">문제가 있는 대상 (예 : "Route LOGIC-A / S30→S40").</param>
/// <param name="Suggestion">수정 제안.</param>
public sealed record DataIssue(IssueSeverity Severity, string Category, string Target, string Message, string Suggestion);

/// <summary>
/// 기준 정보 Health Check : 시뮬레이션을 돌리기 전에 기준 정보의 오류와 이상을 찾는다.
/// 계획 결과가 이상할 때 원인의 상당수는 엔진이 아니라 기준 정보(빠진 값, 모순된 제약, 잘못 입력된 숫자)에 있다.
///   - Error  : 이대로는 실행할 수 없거나 결과가 의미 없음 (참조 오류, 지킬 수 없는 제약)
///   - Warning : 실행은 되지만 확인이 필요함 (설정 누락 의심, 이상치, Capacity 부족)
///   - Info   : 참고 (사용되지 않는 데이터 등)
/// </summary>
public static class DataHealthCheck
{
    public static IReadOnlyList<DataIssue> Run(FabModel model, TimeSpan? capacityHorizon = null)
    {
        var issues = new List<DataIssue>();
        void Add(IssueSeverity s, string cat, string target, string msg, string fix) => issues.Add(new(s, cat, target, msg, fix));

        // 1) 구조 (참조 무결성)
        foreach (var e in model.Validate())
            Add(IssueSeverity.Error, "구조", "모델", e, "참조하는 기준 정보를 추가하거나 잘못된 Id를 고치세요.");

        var usedGroups = model.Routes.SelectMany(r => r.Steps).Select(s => s.ToolGroupId).ToHashSet();
        foreach (var g in model.ToolGroups.Where(g => !usedGroups.Contains(g.Id)))
            Add(IssueSeverity.Info, "구조", $"장비 그룹 {g.Id}", "어떤 Route에서도 사용하지 않는 장비 그룹입니다.", "불필요하면 삭제하세요.");

        foreach (var r in model.Routes.Where(r => model.Lots.All(l => l.Route != r)))
            Add(IssueSeverity.Info, "구조", $"Route {r.Id}", "이 Route로 투입되는 Lot이 없습니다.", "수요가 없는 제품이면 무시해도 됩니다.");

        // 2) 셋업 설정
        var groups = model.ToolGroups.ToDictionary(g => g.Id);
        foreach (var r in model.Routes)
        // (배치 장비는 셋업 키를 레시피로 써서 같은 레시피끼리 묶으므로 셋업 시간이 0이어도 정상)
        foreach (var s in r.Steps.Where(s => s.SetupKey is not null && groups.TryGetValue(s.ToolGroupId, out var g) && g.SetupTime == TimeSpan.Zero && !g.IsBatch))
            Add(IssueSeverity.Warning, "셋업", $"Route {r.Id} / {s.Id}",
                $"셋업 키 '{s.SetupKey}'가 있지만 {s.ToolGroupId}의 셋업 시간이 0분입니다.", $"{s.ToolGroupId} 그룹의 셋업 시간을 입력하세요.");

        foreach (var g in model.ToolGroups.Where(g => g.SetupTime > TimeSpan.Zero &&
                     model.Routes.SelectMany(r => r.Steps).Where(s => s.ToolGroupId == g.Id).All(s => s.SetupKey is null)))
            Add(IssueSeverity.Warning, "셋업", $"장비 그룹 {g.Id}",
                $"셋업 시간({g.SetupTime.TotalMinutes:0}분)이 있지만 셋업 키가 지정된 Step이 없어 셋업이 발생하지 않습니다.", "Step에 셋업 키(레시피/레티클)를 지정하세요.");

        // 3) Q-time 제약
        foreach (var r in model.Routes)
        foreach (var q in r.QTimes)
        {
            var from = r.Steps.ToList().FindIndex(s => s.Id == q.FromStepId);
            var to = r.Steps.ToList().FindIndex(s => s.Id == q.ToStepId);
            var target = $"Route {r.Id} / {q.FromStepId}→{q.ToStepId}";
            if (from < 0 || to < 0)
                Add(IssueSeverity.Error, "Q-time", target, "Route에 없는 Step을 참조합니다.", "Step Id를 확인하세요.");
            else if (from >= to)
                Add(IssueSeverity.Error, "Q-time", target, "시작 Step이 종료 Step보다 뒤에 있습니다.", "From/To 순서를 바꾸세요.");
            else
            {
                // From 종료 ~ To 시작 사이에 끼인 Step들의 처리 시간 + To의 셋업은 Q-time 안에 들어와야 한다
                var between = r.Steps.Skip(from + 1).Take(to - from - 1).Aggregate(TimeSpan.Zero, (s, x) => s + x.ProcessTime);
                var toStep = r.Steps[to];
                var setup = toStep.SetupKey is not null && groups.TryGetValue(toStep.ToolGroupId, out var g) ? g.SetupTime : TimeSpan.Zero;
                if (between + setup > q.Limit)
                    Add(IssueSeverity.Error, "Q-time", target,
                        $"제한 {q.Limit.TotalMinutes:0}분이 대기 없이도 필요한 시간({(between + setup).TotalMinutes:0}분 : 중간 공정 + 셋업)보다 짧아 지킬 수 없습니다.",
                        $"제한을 {(between + setup).TotalMinutes:0}분 이상으로 늘리세요.");
                else if (between + setup > q.Limit * 0.8)
                    Add(IssueSeverity.Warning, "Q-time", target,
                        $"제한 {q.Limit.TotalMinutes:0}분 중 {(between + setup) / q.Limit:0%}를 공정·셋업이 차지해 여유가 거의 없습니다.", "대기가 조금만 생겨도 위반됩니다. 제한 또는 공정 순서를 검토하세요.");
            }
        }

        // 4) 납기
        foreach (var l in model.Lots)
        {
            var raw = l.RemainingProcessTime; // 재공 Lot은 남은 공정만
            if (l.DueTime is not { } due)
                Add(IssueSeverity.Info, "납기", $"Lot {l.Id}", "납기가 없습니다. 납기 KPI에서 제외됩니다.", "납기를 입력하세요.");
            else if (due - l.ReleaseTime < raw)
                Add(IssueSeverity.Error, "납기", $"Lot {l.Id}",
                    $"납기까지 {(due - l.ReleaseTime).TotalMinutes:0}분인데 남은 순수 공정 시간만 {raw.TotalMinutes:0}분이라 지킬 수 없습니다.",
                    $"납기를 투입 + {raw.TotalMinutes * 1.5:0}분(순수 공정 × 1.5) 이후로 조정하세요.");
            else if (due - l.ReleaseTime < raw * 1.5)
                Add(IssueSeverity.Warning, "납기", $"Lot {l.Id}",
                    $"납기 여유가 남은 순수 공정 시간의 {(due - l.ReleaseTime) / raw:0.0}배로 매우 촉박합니다.", "대기 없이 흘러야만 지킬 수 있습니다. 우선순위를 높이거나 납기를 협의하세요.");
        }

        // 5) 공정 시간 이상치 : 같은 장비 그룹 Step들의 중앙값보다 3배 이상 길거나 1/3 이하
        foreach (var grp in model.Routes.SelectMany(r => r.Steps.Select(s => (Route: r, Step: s))).GroupBy(x => x.Step.ToolGroupId))
        {
            var times = grp.Select(x => x.Step.ProcessTime.TotalMinutes).OrderBy(x => x).ToList();
            if (times.Count < 3) continue;
            var median = times[times.Count / 2];
            foreach (var (r, s) in grp.Where(x => x.Step.ProcessTime.TotalMinutes > median * 3 || x.Step.ProcessTime.TotalMinutes < median / 3))
                Add(IssueSeverity.Warning, "공정 시간", $"Route {r.Id} / {s.Id}",
                    $"{s.ProcessTime.TotalMinutes:0}분은 {grp.Key} 그룹 중앙값 {median:0}분과 차이가 큽니다 (입력 오류 가능성).", "단위(분/초)나 자릿수를 확인하세요.");
        }

        // 6) Capacity (기간 지정 시)
        if (capacityHorizon is { } h && model.Validate().Count == 0)
            foreach (var c in CapacityAnalysis.Analyze(model, h).Where(c => c.Status != CapacityStatus.Ok))
                Add(c.Status == CapacityStatus.Short ? IssueSeverity.Warning : IssueSeverity.Info, "Capacity", $"장비 그룹 {c.ToolGroupId}",
                    $"{h.TotalHours:0}시간 기준 예상 부하율 {c.LoadRatio:0%} ({(c.Status == CapacityStatus.Short ? "능력 부족" : "빠듯함")}).",
                    string.Join(" / ", c.Actions.Take(2)));

        return issues.OrderBy(i => i.Severity).ThenBy(i => i.Category).ToList();
    }
}
