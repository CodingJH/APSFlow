using APSFlow.Data;
using APSFlow.Engine.Dispatching;
using APSFlow.Engine.Model;
using APSFlow.Engine.Samples;
using APSFlow.Engine.Simulation;

namespace APSFlow.WinForms;

/// <summary>
/// 메인 화면: 규칙을 골라 시뮬레이션을 실행하고, KPI / Gantt / 상세 표로 결과를 보여준다.
/// 화면 구성은 디자이너 없이 코드로 만든다 (구조를 한눈에 보기 쉽게).
/// </summary>
public sealed class MainForm : Form
{
    private static readonly Color[] ProductPalette =
    [
        Color.FromArgb(52, 120, 198),   // 파랑
        Color.FromArgb(46, 160, 110),   // 초록
        Color.FromArgb(214, 137, 40),   // 주황
        Color.FromArgb(136, 92, 196),   // 보라
    ];

    private readonly string? _conn = Db.ConnectionStringFromEnvironment();
    private readonly FabModel _fab;
    private readonly string _dataSource;
    private readonly IDispatchRule[] _rules = [new FifoRule(), new PriorityRule(), new SptRule(), new QTimeRule(), new SetupRule()];
    private readonly Dictionary<string, Lot> _lotsById;
    private readonly Dictionary<string, Color> _productColors;

    private readonly ToolStripComboBox _ruleCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly FlowLayoutPanel _kpiPanel = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8, 8, 8, 4) };
    private readonly GanttChart _gantt = new() { Location = Point.Empty };
    private readonly DataGridView _toolGrid = CreateGrid();
    private readonly DataGridView _lotGrid = CreateGrid();
    private readonly DataGridView _qtimeGrid = CreateGrid();
    private readonly DataGridView _compareGrid = CreateGrid();
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly TabPage _compareTab = new("규칙 비교");
    private readonly DataGridView _historyGrid = CreateGrid();
    private readonly TabPage _historyTab = new("실행 이력 (DB)");
    private readonly ToolStripButton _saveButton = new("💾 결과 DB 저장");
    private readonly ToolStripStatusLabel _status = new();
    private readonly ToolStripStatusLabel _sourceLabel = new() { Spring = true, TextAlign = ContentAlignment.MiddleRight };

    private List<SimulationResult> _compareResults = [];
    private SimulationResult? _current;

    public MainForm()
    {
        Text = "APSFlow - Fab Scheduling Simulator";
        Font = new Font("맑은 고딕", 9f);
        Size = new Size(1280, 820);
        StartPosition = FormStartPosition.CenterScreen;

        (_fab, _dataSource) = LoadFab();
        _lotsById = _fab.Lots.ToDictionary(l => l.Id);
        _productColors = _fab.Routes
            .Select((r, i) => (r.Id, Color: ProductPalette[i % ProductPalette.Length]))
            .ToDictionary(x => x.Id, x => x.Color);

        BuildLayout();

        _ruleCombo.Items.AddRange(_rules.Select(r => r.Name).ToArray<object>());
        _ruleCombo.SelectedIndex = 0;
        _sourceLabel.Text = $"데이터: {_dataSource}";
        _saveButton.Enabled = _conn is not null;
        Load += (_, _) =>
        {
            RunSelectedRule();
            RefreshHistory();
        };
    }

    /// <summary>
    /// 기준 정보 불러오기: DB 연결 정보가 있으면 Oracle에서, 없거나 실패하면 내장 샘플을 쓴다.
    /// </summary>
    private (FabModel Fab, string Source) LoadFab()
    {
        if (_conn is null)
            return (SampleFab.Create(), $"내장 샘플 (환경 변수 {Db.ConnectionEnvVar} 없음)");

        try
        {
            var fab = new FabRepository(_conn).Load();
            if (fab.Lots.Count > 0)
                return (fab, "Oracle DB");
            return (SampleFab.Create(), "내장 샘플 (DB에 Lot 없음 · 콘솔에서 init-db 실행 필요)");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"DB에서 기준 정보를 읽지 못해 내장 샘플을 사용합니다.\n\n{ex.Message}", "APSFlow",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return (SampleFab.Create(), "내장 샘플 (DB 연결 실패)");
        }
    }

    // ───────────────────────── 화면 구성 ─────────────────────────

    private void BuildLayout()
    {
        var toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 2, 6, 2) };
        var runButton = new ToolStripButton("▶ 실행") { Font = new Font(Font, FontStyle.Bold) };
        var compareButton = new ToolStripButton("전체 규칙 비교");
        var zoomIn = new ToolStripButton("확대 +");
        var zoomOut = new ToolStripButton("축소 −");
        runButton.Click += (_, _) => RunSelectedRule();
        compareButton.Click += (_, _) => CompareAllRules();
        zoomIn.Click += (_, _) => _gantt.PixelsPerMinute *= 1.5;
        zoomOut.Click += (_, _) => _gantt.PixelsPerMinute /= 1.5;
        _saveButton.Click += (_, _) => SaveCurrentResult();
        toolbar.Items.AddRange([
            new ToolStripLabel("디스패칭 규칙"), _ruleCombo, runButton,
            new ToolStripSeparator(), compareButton,
            new ToolStripSeparator(), zoomOut, zoomIn,
            new ToolStripSeparator(), _saveButton,
        ]);

        // Gantt: 스크롤되는 Panel 안에 넣는다
        var ganttPanel = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White };
        ganttPanel.Controls.Add(_gantt);
        var ganttGroup = new GroupBox { Text = "Gantt (장비별 작업)   ▨ 셋업   □ 빨간 테두리 = Hot Lot", Dock = DockStyle.Fill, Padding = new Padding(6) };
        ganttGroup.Controls.Add(ganttPanel);
        ganttGroup.Controls.Add(CreateLegend());

        // 하단 탭
        _tabs.TabPages.Add(CreateTab("장비 가동률", _toolGrid));
        _tabs.TabPages.Add(CreateTab("Lot 결과", _lotGrid));
        _tabs.TabPages.Add(CreateTab("Q-time 위반", _qtimeGrid));
        _compareTab.Controls.Add(_compareGrid);
        _tabs.TabPages.Add(_compareTab);
        _historyTab.Controls.Add(_historyGrid);
        _tabs.TabPages.Add(_historyTab);

        _toolGrid.CellPainting += PaintRatioBars;
        _compareGrid.CellFormatting += HighlightBestInColumn;
        _compareGrid.SelectionChanged += (_, _) => ShowSelectedComparison();

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        split.Panel1.Controls.Add(ganttGroup);
        split.Panel2.Controls.Add(_tabs);

        var statusStrip = new StatusStrip();
        statusStrip.Items.AddRange([_status, _sourceLabel]);

        // Dock은 나중에 추가한 컨트롤이 먼저 자리를 잡으므로 Fill을 가장 먼저 추가
        Controls.Add(split);
        Controls.Add(_kpiPanel);
        Controls.Add(toolbar);
        Controls.Add(statusStrip);

        Shown += (_, _) => split.SplitterDistance = (int)(split.Height * 0.55);
    }

    private Control CreateLegend()
    {
        var legend = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 4) };
        foreach (var (product, color) in _productColors)
        {
            legend.Controls.Add(new Label { BackColor = color, Size = new Size(14, 14), Margin = new Padding(4, 4, 2, 0) });
            legend.Controls.Add(new Label { Text = product, AutoSize = true, Margin = new Padding(0, 3, 12, 0) });
        }
        return legend;
    }

    private static TabPage CreateTab(string title, Control content)
    {
        var page = new TabPage(title);
        page.Controls.Add(content);
        return page;
    }

    private static DataGridView CreateGrid()
    {
        var grid = NewGrid();
        // 데이터가 연결되면 자동 선택을 해제해서 첫 행이 파랗게 가려지지 않게 한다
        grid.DataBindingComplete += (_, _) => grid.ClearSelection();
        return grid;
    }

    private static DataGridView NewGrid() => new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        BackgroundColor = Color.White,
        BorderStyle = BorderStyle.None,
    };

    // ───────────────────────── 실행 ─────────────────────────

    private void RunSelectedRule()
    {
        var rule = _rules[_ruleCombo.SelectedIndex];
        ShowResult(new Simulator(_fab, rule).Run());
    }

    private void CompareAllRules()
    {
        _compareResults = _rules.Select(r => new Simulator(_fab, r).Run()).ToList();

        Bind(_compareGrid, _compareResults.Select(r => new
        {
            Rule = r.RuleName,
            Makespan = Minutes(r.Makespan),
            AvgCT = Minutes(r.AverageCycleTime),
            HotCT = Minutes(SimulationResult.Average(r.Lots.Where(l => l.Priority == SampleFab.HotPriority))),
            MaxCT = Minutes(r.Lots.Max(l => l.CycleTime)),
            Setups = r.TotalSetupCount,
            QTime = r.QTimeViolations.Count,
        }).ToList(),
            "규칙", "Makespan (분)", "평균 CT (분)", "Hot Lot CT (분)", "최대 CT (분)", "셋업 횟수", "Q-time 위반");

        _tabs.SelectedTab = _compareTab;
        _status.Text = "규칙 비교 완료 · 표에서 행을 선택하면 해당 규칙의 Gantt를 볼 수 있습니다. 초록색 = 열별 최선 값";
    }

    private void ShowSelectedComparison()
    {
        if (_compareGrid.SelectedRows.Count == 0 || _compareResults.Count == 0) return;
        var result = _compareResults[_compareGrid.SelectedRows[0].Index];
        _ruleCombo.SelectedIndex = Array.FindIndex(_rules, r => r.Name == result.RuleName);
        ShowResult(result, keepTab: true);
    }

    private void SaveCurrentResult()
    {
        if (_conn is null || _current is null) return;
        try
        {
            var runId = new ResultRepository(_conn).Save(_current);
            RefreshHistory();
            _tabs.SelectedTab = _historyTab;
            _status.Text = $"{_current.RuleName} 결과를 DB에 저장했습니다 (RUN_ID {runId})";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"저장하지 못했습니다.\n\n{ex.Message}", "APSFlow", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RefreshHistory()
    {
        if (_conn is null) return;
        try
        {
            Bind(_historyGrid, new ResultRepository(_conn).ListRuns().Select(r => new
            {
                r.RunId,
                RunAt = r.RunAt.ToString("yyyy-MM-dd HH:mm:ss"),
                r.RuleName,
                r.LotCount,
                Makespan = (int)Math.Round(r.MakespanMin),
                AvgCT = (int)Math.Round(r.AvgCycleTimeMin),
                r.SetupCount,
                r.QTimeViolations,
            }).ToList(),
                "RUN_ID", "실행 시각", "규칙", "Lot 수", "Makespan (분)", "평균 CT (분)", "셋업 횟수", "Q-time 위반");
        }
        catch (Exception ex)
        {
            _status.Text = $"실행 이력을 읽지 못했습니다: {ex.Message}";
        }
    }

    private void ShowResult(SimulationResult result, bool keepTab = false)
    {
        _current = result;
        UpdateKpis(result);

        _gantt.SetData(
            _fab.Tools.Select(t => t.Id).ToList(),
            result.Operations,
            result.Makespan,
            op => _productColors[_lotsById[op.LotId].Route.Id],
            op => _lotsById[op.LotId].Priority == SampleFab.HotPriority);

        Bind(_toolGrid, result.Tools.Select(t => new
        {
            t.ToolId,
            t.ToolGroupId,
            Busy = Minutes(t.BusyTime),
            Setup = Minutes(t.SetupTime),
            t.SetupCount,
            Standby = Minutes(t.E10.Standby),
            t.Utilization,
            t.SetupRatio,
            Uptime = t.E10.UptimeRatio,
        }).ToList(),
            "장비", "장비 그룹", "생산 (분)", "셋업 (분)", "셋업 횟수", "대기 (분)",
            "가동률 (생산)", "셋업 비율 (계획 정지)", "가용률 (E10 Uptime)");

        Bind(_lotGrid, result.Lots.OrderBy(l => l.LotId).Select(l => new
        {
            l.LotId,
            Product = _lotsById[l.LotId].Route.Id,
            Hot = l.Priority == SampleFab.HotPriority ? "HOT" : "",
            Release = Minutes(l.ReleaseTime),
            Completion = Minutes(l.CompletionTime),
            CT = Minutes(l.CycleTime),
            Wait = Minutes(l.TotalWaitTime),
        }).ToList(),
            "Lot", "제품", "Hot", "투입 (분)", "완료 (분)", "Cycle Time (분)", "총 대기 (분)");

        Bind(_qtimeGrid, result.QTimeViolations.Select(v => new
        {
            v.LotId,
            Section = $"{v.FromStepId} → {v.ToStepId}",
            Limit = Minutes(v.Limit),
            Actual = Minutes(v.Actual),
            Excess = Minutes(v.Excess),
        }).ToList(),
            "Lot", "구간", "제한 (분)", "실제 (분)", "초과 (분)");

        if (!keepTab && _tabs.SelectedTab == _compareTab)
            _tabs.SelectedIndex = 0;
        _status.Text = $"{result.RuleName} 실행 완료 · Lot {result.Lots.Count}개, 작업 {result.Operations.Count}건";
    }

    // ───────────────────────── KPI 카드 ─────────────────────────

    private void UpdateKpis(SimulationResult result)
    {
        var hotCt = SimulationResult.Average(result.Lots.Where(l => l.Priority == SampleFab.HotPriority));
        var bottleneck = result.Tools.MaxBy(t => t.Utilization + t.SetupRatio)!;

        _kpiPanel.SuspendLayout();
        _kpiPanel.Controls.Clear();
        _kpiPanel.Controls.AddRange(
        [
            KpiCard("규칙", result.RuleName),
            KpiCard("Makespan", $"{Minutes(result.Makespan)} 분"),
            KpiCard("평균 Cycle Time", $"{Minutes(result.AverageCycleTime)} 분"),
            KpiCard("Hot Lot CT", $"{Minutes(hotCt)} 분"),
            KpiCard("셋업 횟수", $"{result.TotalSetupCount} 회"),
            KpiCard("Q-time 위반", $"{result.QTimeViolations.Count} 건", result.QTimeViolations.Count > 0 ? Color.Crimson : null),
            KpiCard("병목 장비", $"{bottleneck.ToolId} ({bottleneck.Utilization + bottleneck.SetupRatio:P0})"),
        ]);
        _kpiPanel.ResumeLayout();
    }

    private Control KpiCard(string title, string value, Color? valueColor = null)
    {
        var card = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 2, AutoSize = true,
            BackColor = Color.FromArgb(244, 246, 249),
            Padding = new Padding(12, 6, 16, 8), Margin = new Padding(0, 0, 8, 0),
        };
        card.Controls.Add(new Label { Text = title, AutoSize = true, ForeColor = Color.DimGray });
        card.Controls.Add(new Label
        {
            Text = value, AutoSize = true,
            Font = new Font(Font.FontFamily, 13f, FontStyle.Bold),
            ForeColor = valueColor ?? Color.FromArgb(30, 34, 40),
        });
        return card;
    }

    // ───────────────────────── 표 도우미 ─────────────────────────

    /// <summary>목록을 표에 연결하고 열 제목을 순서대로 붙인다.</summary>
    private static void Bind<T>(DataGridView grid, List<T> rows, params string[] headers)
    {
        grid.DataSource = rows;
        for (var i = 0; i < headers.Length && i < grid.Columns.Count; i++)
            grid.Columns[i].HeaderText = headers[i];
        foreach (DataGridViewColumn col in grid.Columns)
            if (col.ValueType == typeof(double))
                col.DefaultCellStyle.Format = "P1";
    }

    /// <summary>
    /// 비교표에서 열마다 가장 좋은 값(작을수록 좋음)을 초록색으로 표시한다.
    /// 그릴 때마다 계산하므로 표가 언제 만들어지든 항상 맞게 표시된다.
    /// </summary>
    private static void HighlightBestInColumn(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        var grid = (DataGridView)sender!;
        if (e.RowIndex < 0 || e.ColumnIndex == 0 || e.Value is not int value) return;

        var best = grid.Rows.Cast<DataGridViewRow>().Min(r => (int)r.Cells[e.ColumnIndex].Value!);
        if (value == best)
            e.CellStyle!.BackColor = Color.FromArgb(214, 240, 222);
    }

    /// <summary>가동률 / 셋업 비율 / 가용률 칸에 막대를 그린다.</summary>
    private void PaintRatioBars(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.Value is not double ratio || e.Graphics is null) return;

        e.PaintBackground(e.CellBounds, true);
        var bounds = e.CellBounds;
        var bar = new Rectangle(bounds.X + 4, bounds.Y + 5, (int)((bounds.Width - 8) * Math.Clamp(ratio, 0, 1)), bounds.Height - 10);
        var color = _toolGrid.Columns[e.ColumnIndex].DataPropertyName switch
        {
            "SetupRatio" => Color.FromArgb(200, 200, 200),
            "Uptime" => Color.FromArgb(190, 225, 200),
            _ => Color.FromArgb(150, 190, 235),
        };
        using (var brush = new SolidBrush(color))
            e.Graphics.FillRectangle(brush, bar);
        TextRenderer.DrawText(e.Graphics, ratio.ToString("P1"), Font, bounds, Color.Black,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        e.Handled = true;
    }

    private static int Minutes(TimeSpan t) => (int)Math.Round(t.TotalMinutes);
}
