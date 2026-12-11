// 테마 목록(표): 가상 모드 ListView 를 직접 그림 — 수십만 줄도 가볍게, 다크/라이트 모두 같은 모양.
// 체크 열(선택), 열 머리 클릭 정렬(숫자 키), 여러 줄 선택, 줄 색, 오른쪽 클릭 메뉴.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NowKit.UI
{
    public sealed class TRow
    {
        public string[] Cells;
        /// <summary>정렬 키 (열마다, 없으면 글자로 정렬)</summary>
        public IComparable[] Keys;
        public bool Checked;
        public Color? Fore;
        /// <summary>막대 열에 그릴 비율 (0~1)</summary>
        public double Bar;
        /// <summary>묶음 머리 줄 (굵게, 체크 없음)</summary>
        public bool Header;
        public object Tag;
        public TRow(object tag, params string[] cells) { Tag = tag; Cells = cells; }
        public TRow K(params IComparable[] keys) { Keys = keys; return this; }
    }

    public sealed class TList : ListView
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        List<TRow> _rows = new List<TRow>();
        public IReadOnlyList<TRow> Rows => _rows;
        public bool Checkable;
        /// <summary>막대를 그릴 열 (-1 = 없음)</summary>
        public int BarColumn = -1;
        /// <summary>머리글 눌러 정렬 (묶음 목록은 끔)</summary>
        public bool Sortable = true;
        /// <summary>마지막 열을 남은 폭에 맞춰 늘림</summary>
        public bool FillLast = true;
        public Color? BarColor;
        public event Action CheckedChanged;
        public event Action<TRow> RowActivated;
        public Func<TRow, ContextMenuStrip> RowMenu;
        /// <summary>첫 열 앞에 아이콘 그리기 (상자 크기 = 줄 높이 - 8). null 이면 없음</summary>
        public Action<Graphics, Rectangle, TRow> IconPainter;
        int _sortCol = -1; bool _sortDesc;
        readonly List<int> _align = new List<int>();

        public TList()
        {
            View = View.Details; OwnerDraw = true; VirtualMode = true; FullRowSelect = true; HideSelection = false;
            BorderStyle = BorderStyle.None; HeaderStyle = ColumnHeaderStyle.Clickable; DoubleBuffered = true;
            var t = T.Cur; BackColor = t.Surface; ForeColor = t.Text; Font = t.Font;
            RetrieveVirtualItem += (s, e) =>
            {
                var r = e.ItemIndex < _rows.Count ? _rows[e.ItemIndex] : null;
                var it = new ListViewItem(r?.Cells.Length > 0 ? r.Cells[0] : "");
                for (int i = 1; i < Columns.Count; i++) it.SubItems.Add(r != null && i < r.Cells.Length ? r.Cells[i] : "");
                e.Item = it;
            };
            DrawColumnHeader += OnHeader;
            DrawItem += (s, e) => { };
            DrawSubItem += OnCell;
            ColumnClick += (s, e) => { if (!Sortable) return; if (_sortCol == e.Column) _sortDesc = !_sortDesc; else { _sortCol = e.Column; _sortDesc = e.Column > 0 && _rows.Count > 0 && _rows[0].Keys != null && e.Column < _rows[0].Keys.Length && !(_rows[0].Keys[e.Column] is string); } DoSort(); };
            MouseClick += (s, e) =>
            {
                var hit = HitTest(e.Location);
                if (e.Button == MouseButtons.Left && Checkable && hit.Item != null && e.X < T.Dpi(28) && !_rows[hit.Item.Index].Header) { Toggle(hit.Item.Index); }
                if (e.Button == MouseButtons.Right && hit.Item != null && RowMenu != null) { var m = RowMenu(_rows[hit.Item.Index]); if (m != null) { I18n.HookStrip(m); m.Renderer = new TMenuRenderer(); m.Show(this, e.Location); } }
            };
            MouseDoubleClick += (s, e) => { var hit = HitTest(e.Location); if (hit.Item != null && !(Checkable && e.X < T.Dpi(28))) RowActivated?.Invoke(_rows[hit.Item.Index]); };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Space && Checkable) { var sel = SelectedIndices.Cast<int>().ToList(); bool to = sel.Count > 0 && !_rows[sel[0]].Checked; foreach (int i in sel) if (!_rows[i].Header) _rows[i].Checked = to; Invalidate(); CheckedChanged?.Invoke(); e.Handled = true; }
                else if (e.KeyCode == Keys.Enter && SelectedIndices.Count > 0) RowActivated?.Invoke(_rows[SelectedIndices[0]]);
                else if (e.Control && e.KeyCode == Keys.A) { for (int i = 0; i < _rows.Count; i++) Items[i].Selected = true; e.Handled = true; }
            };
        }

        bool _fitting;
        void FitLast()
        {
            if (!FillLast || _fitting || Columns.Count == 0 || !IsHandleCreated) return;
            _fitting = true;
            try
            {
                int used = 0; for (int i = 0; i < Columns.Count - 1; i++) used += Columns[i].Width;
                int w = ClientSize.Width - used - 1;
                var last = Columns[Columns.Count - 1];
                last.Width = Math.Max(T.Dpi(140), w);
            }
            finally { _fitting = false; }
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); FitLast(); }
        protected override void OnColumnWidthChanged(ColumnWidthChangedEventArgs e) { base.OnColumnWidthChanged(e); if (e.ColumnIndex != Columns.Count - 1) FitLast(); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            FitLast();
            if (T.Cur.Dark) { SetWindowTheme(Handle, "DarkMode_Explorer", null); var hdr = SendMessage(Handle, 0x101F, IntPtr.Zero, IntPtr.Zero); if (hdr != IntPtr.Zero) SetWindowTheme(hdr, "DarkMode_ItemsView", null); }
            else SetWindowTheme(Handle, "Explorer", null);
        }

        /// <summary>열 추가 (폭은 96dpi 기준, align: 0 왼쪽 · 1 오른쪽 · 2 가운데)</summary>
        public TList Col(string text, int width, int align = 0)
        {
            Columns.Add(I18n.T(text), T.Dpi(width) + (Columns.Count == 0 && Checkable ? T.Dpi(24) : 0));
            _align.Add(align); return this;
        }

        public void SetRows(IEnumerable<TRow> rows)
        {
            var sel = SelectedRows.Select(r => r.Tag).ToList();
            _rows = rows.ToList();
            if (_sortCol >= 0) SortList();
            VirtualListSize = _rows.Count;
            SelectedIndices.Clear();
            if (sel.Count > 0) for (int i = 0; i < _rows.Count && i < 5000; i++) if (_rows[i].Tag != null && sel.Contains(_rows[i].Tag)) SelectedIndices.Add(i);
            Invalidate();
        }
        public void RefreshRows() { Invalidate(); }

        public IEnumerable<TRow> CheckedRows => _rows.Where(r => r.Checked);
        public IEnumerable<TRow> SelectedRows => SelectedIndices.Cast<int>().Where(i => i < _rows.Count).Select(i => _rows[i]).ToList();
        public void CheckAll(bool on) { foreach (var r in _rows) if (!r.Header) r.Checked = on; Invalidate(); CheckedChanged?.Invoke(); }
        void Toggle(int i) { _rows[i].Checked = !_rows[i].Checked; RedrawItems(i, i, false); CheckedChanged?.Invoke(); }

        void DoSort() { SortList(); Invalidate(); Columns[0].Text = Columns[0].Text; }
        void SortList()
        {
            int c = _sortCol; bool d = _sortDesc;
            Comparison<TRow> cmp = (a, b) =>
            {
                IComparable ka = a.Keys != null && c < a.Keys.Length ? a.Keys[c] : null, kb = b.Keys != null && c < b.Keys.Length ? b.Keys[c] : null;
                int r = ka != null && kb != null && ka.GetType() == kb.GetType() ? ka.CompareTo(kb) : string.Compare(c < a.Cells.Length ? a.Cells[c] : "", c < b.Cells.Length ? b.Cells[c] : "", StringComparison.CurrentCultureIgnoreCase);
                return d ? -r : r;
            };
            var arr = _rows.ToArray();
            // 안정 정렬
            var idx = Enumerable.Range(0, arr.Length).ToArray();
            Array.Sort(idx, (x, y) => { int r = cmp(arr[x], arr[y]); return r != 0 ? r : x.CompareTo(y); });
            _rows = idx.Select(i => arr[i]).ToList();
        }

        void OnHeader(object s, DrawListViewColumnHeaderEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics;
            using (var b = new SolidBrush(t.Surface2)) g.FillRectangle(b, e.Bounds);
            using (var p = new Pen(t.Border)) { g.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1); g.DrawLine(p, e.Bounds.Right - 1, e.Bounds.Top + 4, e.Bounds.Right - 1, e.Bounds.Bottom - 5); }
            var r = Rectangle.Inflate(e.Bounds, -T.Dpi(8), 0);
            if (e.ColumnIndex == 0 && Checkable) r.X += T.Dpi(24);
            string txt = e.Header.Text + (e.ColumnIndex == _sortCol ? (_sortDesc ? "  ▾" : "  ▴") : "");
            TextRenderer.DrawText(g, txt, t.Small, r, t.SubText, Flags(e.ColumnIndex) | TextFormatFlags.VerticalCenter);
        }

        TextFormatFlags Flags(int col) => TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | (col < _align.Count && _align[col] == 1 ? TextFormatFlags.Right : col < _align.Count && _align[col] == 2 ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left);

        void OnCell(object s, DrawListViewSubItemEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics;
            if (e.ItemIndex >= _rows.Count) return;
            var row = _rows[e.ItemIndex];
            bool sel = SelectedIndices.Contains(e.ItemIndex);
            Color bg = sel ? Kit.Mix(t.Surface, t.Accent, t.Dark ? 0.30 : 0.16) : row.Header ? t.Surface2 : (e.ItemIndex % 2 == 1 ? Kit.Mix(t.Surface, t.Surface2, 0.5) : t.Surface);
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, e.Bounds);
            var r = Rectangle.Inflate(e.Bounds, -T.Dpi(8), 0);
            if (e.ColumnIndex == 0 && Checkable && !row.Header)
            {
                var cb = new Rectangle(e.Bounds.X + T.Dpi(8), e.Bounds.Y + (e.Bounds.Height - T.Dpi(14)) / 2, T.Dpi(14), T.Dpi(14));
                Theme.HQ(g);
                using (var p = Theme.RoundRect(cb, 3))
                {
                    if (row.Checked) { using (var b = new SolidBrush(t.Accent)) g.FillPath(b, p); using (var pen = new Pen(t.AccentText, T.Dpi(2))) g.DrawLines(pen, new[] { new Point(cb.X + T.Dpi(3), cb.Y + T.Dpi(7)), new Point(cb.X + T.Dpi(6), cb.Y + T.Dpi(10)), new Point(cb.X + T.Dpi(11), cb.Y + T.Dpi(4)) }); }
                    else using (var pen = new Pen(t.InputBorder, 1.2f)) g.DrawPath(pen, p);
                }
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                r.X += T.Dpi(24); r.Width -= T.Dpi(24);
            }
            if (e.ColumnIndex == 0 && IconPainter != null && !row.Header)
            {
                int sz = Math.Min(T.Dpi(20), e.Bounds.Height - T.Dpi(8));
                IconPainter(g, new Rectangle(r.X, e.Bounds.Y + (e.Bounds.Height - sz) / 2, sz, sz), row);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                r.X += sz + T.Dpi(8); r.Width -= sz + T.Dpi(8);
            }
            if (e.ColumnIndex == BarColumn && row.Bar > 0)
            {
                var br = new Rectangle(r.X, e.Bounds.Y + e.Bounds.Height / 2 - T.Dpi(9), Math.Max(2, (int)(r.Width * Math.Min(1, row.Bar))), T.Dpi(18));
                using (var b = new SolidBrush(Kit.Mix(bg, BarColor ?? t.Accent, t.Dark ? 0.45 : 0.28))) g.FillRectangle(b, br);
            }
            string txt = e.ColumnIndex < row.Cells.Length ? row.Cells[e.ColumnIndex] : "";
            Color fc = row.Fore ?? (e.ColumnIndex == 0 ? t.Text : t.SubText);
            if (sel && row.Fore == null) fc = t.Text;
            TextRenderer.DrawText(g, txt, row.Header ? t.Bold : t.Font, r, row.Header ? t.Text : fc, Flags(e.ColumnIndex) | TextFormatFlags.VerticalCenter);
        }

        /// <summary>줄 높이 (이미지 목록으로 키움)</summary>
        public void SetRowHeight(int h) { SmallImageList = new ImageList { ImageSize = new Size(1, T.Dpi(h)) }; }
    }
}
