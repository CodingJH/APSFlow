using System.ComponentModel;
using System.Drawing.Drawing2D;
using APSFlow.Engine.Simulation;

namespace APSFlow.WinForms;

/// <summary>
/// 장비별 작업을 시간축 위 막대로 그리는 Gantt 차트.
/// 한 줄 = 장비 1대, 막대 1개 = OperationRecord 1개 (회색 빗금 = 셋업, 색 막대 = 공정).
/// 스크롤은 부모 Panel(AutoScroll)이 담당하고, 이 컨트롤은 내용 크기만큼 커진다.
/// </summary>
public sealed class GanttChart : Control
{
    // 96 DPI 기준 크기 (고해상도 화면에서는 DeviceDpi에 맞춰 키운다)
    private const int BaseRowHeight = 34;
    private const int BaseHeaderHeight = 28;
    private const int BaseLabelWidth = 90;
    private const int BaseRightPadding = 40;

    private readonly ToolTip _toolTip = new() { InitialDelay = 200, ReshowDelay = 100 };
    private IReadOnlyList<string> _tools = [];
    private IReadOnlyList<OperationRecord> _operations = [];
    private TimeSpan _end;
    private Func<OperationRecord, Color> _colorOf = _ => Color.SteelBlue;
    private Func<OperationRecord, bool> _isHot = _ => false;
    private OperationRecord? _hovered;
    private double _pixelsPerMinute = 2;

    public GanttChart()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        BackColor = Color.White;
    }

    /// <summary>1분을 몇 픽셀로 그릴지 (확대/축소).</summary>
    [DefaultValue(2.0)]
    public double PixelsPerMinute
    {
        get => _pixelsPerMinute;
        set
        {
            _pixelsPerMinute = Math.Clamp(value, 0.25, 16);
            UpdateSize();
            Invalidate();
        }
    }

    public void SetData(IReadOnlyList<string> tools, IReadOnlyList<OperationRecord> operations, TimeSpan end,
        Func<OperationRecord, Color> colorOf, Func<OperationRecord, bool> isHot)
    {
        _tools = tools;
        _operations = operations;
        _end = end;
        _colorOf = colorOf;
        _isHot = isHot;
        _hovered = null;
        UpdateSize();
        Invalidate();
    }

    private float DpiScale => DeviceDpi / 96f;
    private int RowHeight => (int)(BaseRowHeight * DpiScale);
    private int HeaderHeight => (int)(BaseHeaderHeight * DpiScale);
    private int LabelWidth => (int)(BaseLabelWidth * DpiScale);

    private float X(TimeSpan t) => LabelWidth + (float)(t.TotalMinutes * _pixelsPerMinute);

    private void UpdateSize()
    {
        Size = new Size(
            (int)X(_end) + (int)(BaseRightPadding * DpiScale),
            HeaderHeight + _tools.Count * RowHeight + 1);
    }

    private RectangleF BarRect(OperationRecord op)
    {
        var row = IndexOf(op.ToolId);
        var top = HeaderHeight + row * RowHeight + RowHeight * 0.18f;
        return RectangleF.FromLTRB(X(op.Start), top, X(op.End), top + RowHeight * 0.64f);
    }

    private int IndexOf(string toolId)
    {
        for (var i = 0; i < _tools.Count; i++)
            if (_tools[i] == toolId) return i;
        return -1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None;
        g.Clear(BackColor);
        if (_tools.Count == 0) return;

        DrawGrid(g);
        foreach (var op in _operations)
            DrawOperation(g, op);
    }

    private void DrawGrid(Graphics g)
    {
        using var rowBrush = new SolidBrush(Color.FromArgb(246, 248, 250));
        using var gridPen = new Pen(Color.FromArgb(225, 228, 232));
        using var headerBrush = new SolidBrush(Color.FromArgb(240, 242, 245));
        using var textBrush = new SolidBrush(Color.FromArgb(60, 64, 72));

        // 장비 줄 배경 + 이름
        for (var i = 0; i < _tools.Count; i++)
        {
            var top = HeaderHeight + i * RowHeight;
            if (i % 2 == 1)
                g.FillRectangle(rowBrush, 0, top, Width, RowHeight);
            g.DrawLine(gridPen, 0, top + RowHeight, Width, top + RowHeight);
            TextRenderer.DrawText(g, _tools[i], Font, new Rectangle(8, top, LabelWidth - 8, RowHeight),
                textBrush.Color, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        }

        // 시간축 : 확대 정도에 따라 눈금 간격 조정
        g.FillRectangle(headerBrush, 0, 0, Width, HeaderHeight);
        var stepMinutes = _pixelsPerMinute >= 4 ? 30 : _pixelsPerMinute >= 1 ? 60 : 120;
        for (var m = 0; m <= _end.TotalMinutes + stepMinutes; m += stepMinutes)
        {
            var x = X(TimeSpan.FromMinutes(m));
            g.DrawLine(gridPen, x, HeaderHeight, x, Height);
            var label = m % 60 == 0 ? $"{m / 60}h" : $"{m / 60}h{m % 60:00}";
            TextRenderer.DrawText(g, label, Font, new Point((int)x + 3, (HeaderHeight - Font.Height) / 2), textBrush.Color);
        }

        g.DrawLine(Pens.DarkGray, LabelWidth, 0, LabelWidth, Height);
        g.DrawLine(Pens.DarkGray, 0, HeaderHeight, Width, HeaderHeight);
    }

    private void DrawOperation(Graphics g, OperationRecord op)
    {
        var rect = BarRect(op);
        var color = _colorOf(op);

        // 셋업 구간 : 회색 빗금
        if (op.SetupTime > TimeSpan.Zero)
        {
            var setupRect = rect with { Width = X(op.ProcessStart) - rect.X };
            using var hatch = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.Gray, Color.Gainsboro);
            g.FillRectangle(hatch, setupRect);
        }

        // 공정 구간
        var processRect = RectangleF.FromLTRB(X(op.ProcessStart), rect.Top, rect.Right, rect.Bottom);
        using (var brush = new SolidBrush(op == _hovered ? ControlPaint.Light(color, 0.4f) : color))
            g.FillRectangle(brush, processRect);

        // 테두리 : Hot Lot은 빨간 굵은 선
        using var pen = _isHot(op) ? new Pen(Color.Crimson, 2.5f * DpiScale) : new Pen(ControlPaint.Dark(color, 0.1f));
        g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);

        // 막대가 충분히 넓으면 Lot 이름 표시
        var textSize = TextRenderer.MeasureText(op.LotId, Font);
        if (processRect.Width > textSize.Width + 4)
            TextRenderer.DrawText(g, op.LotId, Font, Rectangle.Round(processRect), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = _operations.LastOrDefault(op => BarRect(op).Contains(e.Location));
        if (hit == _hovered) return;

        _hovered = hit;
        Invalidate();
        if (hit is null)
        {
            _toolTip.Hide(this);
            return;
        }

        var text =
            $"{hit.LotId}  {hit.StepId}  @ {hit.ToolId}\n" +
            $"대기  {Fmt(hit.WaitTime)} (대기열 진입 {Fmt(hit.QueueEntered)})\n" +
            (hit.SetupTime > TimeSpan.Zero ? $"셋업  {Fmt(hit.SetupTime)}\n" : "") +
            $"공정  {Fmt(hit.ProcessStart)} ~ {Fmt(hit.End)} ({hit.ProcessTime.TotalMinutes:0}분)";
        _toolTip.Show(text, this, e.X + 16, e.Y + 16);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = null;
        _toolTip.Hide(this);
        Invalidate();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        UpdateSize();
    }

    private static string Fmt(TimeSpan t) => $"{(int)t.TotalHours}:{t.Minutes:00}";

    protected override void Dispose(bool disposing)
    {
        if (disposing) _toolTip.Dispose();
        base.Dispose(disposing);
    }
}
