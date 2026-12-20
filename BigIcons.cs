/*
  BigIcons - KeePass 2.x plugin
  Makes the icons (and therefore the rows) bigger in the groups tree
  and in the entries list. Sizes are set in Tools > Big Icons.

  made by MrJoelPt
*/

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;

using KeePass.Forms;
using KeePass.Plugins;
using KeePass.UI;
using KeePass.App.Configuration;

using KeePassLib;

[assembly: AssemblyTitle("BigIcons")]
[assembly: AssemblyDescription("Bigger icons and rows in the KeePass groups tree and entries list.")]
[assembly: AssemblyCompany("MrJoelPt")]
[assembly: AssemblyProduct("KeePass Plugin")]
[assembly: AssemblyCopyright("made by MrJoelPt")]
[assembly: AssemblyVersion("1.5.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]

namespace BigIcons
{
	public sealed class BigIconsExt : Plugin
	{
		private const string CfgEntries = "BigIcons.EntrySize";
		private const string CfgGroups = "BigIcons.GroupSize";
		private const string OurTag = "BigIcons.ImageList";
		private static readonly int[] Sizes = new int[] { 16, 20, 24, 32, 40, 48, 64 };

		private IPluginHost m_host = null;
		private MainForm m_mf = null;
		private TreeView m_tv = null;
		private ListView m_lv = null;
		private Timer m_timer = null;

		private int m_szEntries = 32;
		private int m_szGroups = 32;

		// What KeePass last gave us, so we notice when it rebuilds its icon list
		private ImageList m_ilLastSource = null;
		private PwDatabase m_pdLast = null;
		private int m_nLastCustom = -2;
		private int m_nLastSourceCount = -1;
		private ImageList m_ilEntries = null;
		private ImageList m_ilGroups = null;
		private int m_nOrigTreeItemHeight = -1;
		private int m_nTreeHeightApplied = -1;

		private List<Image> m_lStdHighRes = null;

		public override bool Initialize(IPluginHost host)
		{
			if(host == null) return false;
			m_host = host;
			m_mf = host.MainWindow;

			m_szEntries = (int)host.CustomConfig.GetLong(CfgEntries, 32);
			m_szGroups = (int)host.CustomConfig.GetLong(CfgGroups, 32);

			m_tv = FindControl<TreeView>("m_tvGroups");
			m_lv = FindControl<ListView>("m_lvEntries");
			if((m_tv == null) || (m_lv == null)) return false;

			m_nOrigTreeItemHeight = m_tv.ItemHeight;

			m_mf.UIStateUpdated += this.OnSomethingChanged;
			m_mf.FileOpened += this.OnSomethingChanged;
			m_mf.FileClosed += this.OnSomethingChanged;

			// KeePass rebuilds its icon list in a few places without raising an
			// event, so also check twice a second (very cheap: a reference compare).
			m_timer = new Timer();
			m_timer.Interval = 500;
			m_timer.Tick += this.OnSomethingChanged;
			m_timer.Start();

			Apply(true);
			return true;
		}

		public override void Terminate()
		{
			if(m_timer != null) { m_timer.Stop(); m_timer.Dispose(); m_timer = null; }
			if(m_mf != null)
			{
				m_mf.UIStateUpdated -= this.OnSomethingChanged;
				m_mf.FileOpened -= this.OnSomethingChanged;
				m_mf.FileClosed -= this.OnSomethingChanged;
			}
		}

		public override string UpdateUrl
		{
			get { return null; }
		}

		public override ToolStripMenuItem GetMenuItem(PluginMenuType t)
		{
			if(t != PluginMenuType.Main) return null;

			ToolStripMenuItem tsmi = new ToolStripMenuItem("Big Icons");
			tsmi.DropDownItems.Add(BuildSizeMenu("Entries list icon size", true));
			tsmi.DropDownItems.Add(BuildSizeMenu("Groups tree icon size", false));
			tsmi.DropDownItems.Add(new ToolStripSeparator());
			ToolStripMenuItem about = new ToolStripMenuItem("About BigIcons...");
			about.Click += delegate(object sender, EventArgs e)
			{
				using(AboutBigIconsForm f = new AboutBigIconsForm())
					f.ShowDialog(m_mf);
			};
			tsmi.DropDownItems.Add(about);
			return tsmi;
		}

		private ToolStripMenuItem BuildSizeMenu(string strText, bool bEntries)
		{
			ToolStripMenuItem tsmi = new ToolStripMenuItem(strText);
			foreach(int sz in Sizes)
			{
				int szLocal = sz;
				string strLabel = ((sz == 16) ? "16 px (KeePass default)" : (sz.ToString() + " px"));
				ToolStripMenuItem it = new ToolStripMenuItem(strLabel);
				it.Click += delegate(object sender, EventArgs e)
				{
					if(bEntries)
					{
						m_szEntries = szLocal;
						m_host.CustomConfig.SetLong(CfgEntries, szLocal);
					}
					else
					{
						m_szGroups = szLocal;
						m_host.CustomConfig.SetLong(CfgGroups, szLocal);
					}
					Apply(true);
				};
				tsmi.DropDownItems.Add(it);
			}
			tsmi.DropDownOpening += delegate(object sender, EventArgs e)
			{
				int cur = (bEntries ? m_szEntries : m_szGroups);
				for(int i = 0; i < tsmi.DropDownItems.Count; ++i)
				{
					ToolStripMenuItem it = tsmi.DropDownItems[i] as ToolStripMenuItem;
					if(it != null) it.Checked = (Sizes[i] == cur);
				}
			};
			return tsmi;
		}

		private void OnSomethingChanged(object sender, EventArgs e)
		{
			Apply(false);
		}

		private void Apply(bool bForce)
		{
			try
			{
				ImageList ilSource = m_mf.ClientIcons;
				if(ilSource == null) return;

				PwDatabase pdCur = m_host.Database;
				int nCustom = (((pdCur != null) && pdCur.IsOpen) ? pdCur.CustomIcons.Count : -1);
				bool bSourceChanged = !object.ReferenceEquals(ilSource, m_ilLastSource) ||
					!object.ReferenceEquals(pdCur, m_pdLast) || (nCustom != m_nLastCustom) ||
					(ilSource.Images.Count != m_nLastSourceCount);
				m_pdLast = pdCur;
				m_nLastCustom = nCustom;
				m_nLastSourceCount = ilSource.Images.Count;

				// Entries list
				object fluent = FindFluentPainter();
				if(fluent != null) ApplyWithFluentTheme(fluent, ilSource, bForce || bSourceChanged);
				else if(m_szEntries <= 16)
				{
					if(IsOurs(m_lv.SmallImageList))
						m_lv.SmallImageList = ilSource;
				}
				else
				{
					if(bForce || bSourceChanged || (m_ilEntries == null) ||
						(m_ilEntries.ImageSize.Height != Scale(m_szEntries)))
						m_ilEntries = BuildList(ilSource, Scale(m_szEntries));
					// Only replace KeePass' own list. If another plugin (e.g. a theme
					// plugin) has put its own list here, leave it alone: fighting over
					// it made the rows jump up and down in v1/v2.
					ImageList ilCur = m_lv.SmallImageList;
					if(!object.ReferenceEquals(ilCur, m_ilEntries) && IsKeePassList(ilCur, ilSource))
					{
						m_lv.BeginUpdate();
						try { m_lv.SmallImageList = m_ilEntries; }
						finally { m_lv.EndUpdate(); }
					}
				}

				// Groups tree
				if(m_szGroups <= 16)
				{
					if(IsOurs(m_tv.ImageList))
					{
						m_tv.ImageList = ilSource;
						if(m_nOrigTreeItemHeight > 0) m_tv.ItemHeight = m_nOrigTreeItemHeight;
						m_nTreeHeightApplied = -1;
					}
				}
				else
				{
					int px = Scale(m_szGroups);
					if(bForce || bSourceChanged || (m_ilGroups == null) ||
						(m_ilGroups.ImageSize.Height != px))
					{
						if(m_szGroups == m_szEntries && (m_ilEntries != null) &&
							(m_ilEntries.ImageSize.Height == px))
							m_ilGroups = m_ilEntries;
						else m_ilGroups = BuildList(ilSource, px);
					}
					// Windows TreeViews only accept even row heights; asking for an odd
					// one gets silently rounded, which made v1 re-apply it forever
					// (the up/down stutter). Use an even height and only touch the
					// control when something really changed.
					int h = px + Scale(4);
					if((h % 2) != 0) ++h;

					ImageList ilTreeCur = m_tv.ImageList;
					bool bOurs = object.ReferenceEquals(ilTreeCur, m_ilGroups);
					bool bListReplaced = (!bOurs && IsKeePassList(ilTreeCur, ilSource));
					if(bListReplaced) m_nTreeHeightApplied = -1;
					if(bListReplaced || (bOurs && ((h != m_nTreeHeightApplied) || (m_tv.ItemHeight != h))))
					{
						m_tv.BeginUpdate();
						try
						{
							if(bListReplaced) m_tv.ImageList = m_ilGroups;
							m_tv.ItemHeight = h;
						}
						finally { m_tv.EndUpdate(); }
						m_nTreeHeightApplied = h;
					}
				}

				m_ilLastSource = ilSource;
			}
			catch(Exception) { } // Never break KeePass because of a cosmetic plugin
		}

		// True if the control currently shows KeePass' own icon list (or none),
		// i.e. not a list another plugin installed.
		private static bool IsKeePassList(ImageList ilCur, ImageList ilKeePass)
		{
			return ((ilCur == null) || object.ReferenceEquals(ilCur, ilKeePass) ||
				IsOurs(ilCur));
		}

		private static bool IsOurs(ImageList il)
		{
			return ((il != null) && OurTag.Equals(il.Tag as string));
		}

		// ---- FluentTheme (Günther Schoder) compatibility ----------------------
		// FluentTheme draws the entries list itself: it puts a blank "spacer" icon
		// list on the ListView to set the row height, and draws each entry's icon
		// from the list it found there before (its field m_orig), at that list's
		// size. So instead of swapping the ListView's list (which made the rows
		// jump), we hand our big list to FluentTheme and raise its row height.
		private const string FluentRowCfg = "FluentTheme.RowHeight";
		private const int FluentMaxRow = 44; // FluentTheme clamps its row height to 20..44
		private object m_fluent = null;

		private object FindFluentPainter()
		{
			try
			{
				if(m_fluent != null)
				{
					// Drop it if FluentTheme detached its painter (theme switched off)
					FieldInfo fiAtt = m_fluent.GetType().GetField("m_attached",
						BindingFlags.Instance | BindingFlags.NonPublic);
					if((fiAtt == null) || (bool)fiAtt.GetValue(m_fluent)) return m_fluent;
					m_fluent = null;
				}
				FieldInfo fiKey = typeof(ListView).GetField("EVENT_DRAWSUBITEM",
					BindingFlags.Static | BindingFlags.NonPublic);
				PropertyInfo piEvents = typeof(Component).GetProperty("Events",
					BindingFlags.Instance | BindingFlags.NonPublic);
				if((fiKey == null) || (piEvents == null)) return null;
				EventHandlerList ehl = (piEvents.GetValue(m_lv, null) as EventHandlerList);
				if(ehl == null) return null;
				Delegate d = ehl[fiKey.GetValue(null)];
				if(d == null) return null;
				foreach(Delegate one in d.GetInvocationList())
				{
					object t = one.Target;
					if((t != null) && (t.GetType().Name == "EntryListPainter") &&
						(t.GetType().GetField("m_orig", BindingFlags.Instance |
						BindingFlags.NonPublic) != null))
					{
						m_fluent = t;
						return t;
					}
				}
			}
			catch(Exception) { }
			return null;
		}

		private int EntriesSizeWithFluent()
		{
			return Math.Min(m_szEntries, FluentMaxRow - 8);
		}

		private void ApplyWithFluentTheme(object painter, ImageList ilSource, bool bRebuild)
		{
			Type t = painter.GetType();
			BindingFlags bf = BindingFlags.Instance | BindingFlags.NonPublic;
			FieldInfo fiOrig = t.GetField("m_orig", bf);
			FieldInfo fiRow = t.GetField("m_rowH", bf);
			MethodInfo miEnsure = t.GetMethod("EnsureState", BindingFlags.Instance |
				BindingFlags.Public | BindingFlags.NonPublic);
			if(fiOrig == null) return;

			ImageList ilOrig = (fiOrig.GetValue(painter) as ImageList);
			bool bChanged = false;

			if(m_szEntries <= 16)
			{
				if(IsOurs(ilOrig)) { fiOrig.SetValue(painter, ilSource); bChanged = true; }
			}
			else
			{
				int sz = EntriesSizeWithFluent();
				int px = Scale(sz);
				if(bRebuild || (m_ilEntries == null) || (m_ilEntries.ImageSize.Height != px))
					m_ilEntries = BuildList(ilSource, px);

				if(!object.ReferenceEquals(ilOrig, m_ilEntries))
				{
					fiOrig.SetValue(painter, m_ilEntries);
					bChanged = true;
				}

				// Make FluentTheme's rows tall enough (its own setting, so its
				// "Row height" menu and our size stay in step instead of fighting)
				int needRow = sz + 8;
				if(m_host.CustomConfig.GetLong(FluentRowCfg, 28) < needRow)
					m_host.CustomConfig.SetLong(FluentRowCfg, needRow);
				if(fiRow != null)
				{
					int curRow = (int)fiRow.GetValue(painter);
					if(curRow < needRow) { fiRow.SetValue(painter, needRow); bChanged = true; }
				}
			}

			if(bChanged)
			{
				if(miEnsure != null) miEnsure.Invoke(painter, null);
				m_lv.Invalidate();
			}
		}

		private static int Scale(int px)
		{
			return DpiUtil.ScaleIntY(px);
		}

		// Builds a list with the same order KeePass uses: standard icons first,
		// then the active database's custom icons, rendered at the new size.
		private ImageList BuildList(ImageList ilSource, int px)
		{
			List<Image> lAll = new List<Image>();

			List<Image> lStd = GetStandardIcons();
			int nStd = (int)PwIcon.Count;
			for(int i = 0; i < nStd; ++i)
			{
				Image src = null;
				if((lStd != null) && (i < lStd.Count)) src = lStd[i];
				else if(i < ilSource.Images.Count) src = ilSource.Images[i];
				lAll.Add(ResizeHq(src, px));
			}

			PwDatabase pd = m_host.Database;
			bool bCustomDone = false;
			if((pd != null) && pd.IsOpen)
			{
				try
				{
					List<Image> lCustom = UIUtil.BuildImageListEx(pd.CustomIcons, px, px);
					if(lCustom != null) { lAll.AddRange(lCustom); bCustomDone = true; }
				}
				catch(Exception) { }
			}
			if(!bCustomDone)
			{
				for(int i = nStd; i < ilSource.Images.Count; ++i)
					lAll.Add(ResizeHq(ilSource.Images[i], px));
			}

			// Keep the list exactly as long as KeePass' one so indices match
			while(lAll.Count < ilSource.Images.Count)
				lAll.Add(ResizeHq(ilSource.Images[lAll.Count], px));

			ImageList il = new ImageList();
			il.Tag = OurTag; // lets us recognise every list we built, old or new
			il.ColorDepth = ColorDepth.Depth32Bit;
			il.ImageSize = new Size(px, px);
			il.Images.AddRange(lAll.ToArray());
			return il;
		}

		// KeePass ships high-res standard icons internally; read them via
		// reflection so the default icons stay sharp too. Falls back to
		// upscaling the 16 px ones if KeePass ever changes this.
		private List<Image> GetStandardIcons()
		{
			if(m_lStdHighRes != null) return m_lStdHighRes;
			try
			{
				Assembly asm = typeof(MainForm).Assembly;
				Type tRes = asm.GetType("KeePass.Properties.Resources");
				Type tAr = asm.GetType("KeePass.Util.Archive.ImageArchive");
				if((tRes == null) || (tAr == null)) return null;

				PropertyInfo pi = tRes.GetProperty("Images_Client_HighRes",
					BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
				if(pi == null) return null;
				byte[] pb = (pi.GetValue(null, null) as byte[]);
				if(pb == null) return null;

				object ar = Activator.CreateInstance(tAr, true);
				tAr.GetMethod("Load").Invoke(ar, new object[] { pb });
				MethodInfo mi = tAr.GetMethod("GetImages", new Type[] {
					typeof(int), typeof(int), typeof(bool) });
				// Ask for a large size once; we scale down per list
				m_lStdHighRes = (mi.Invoke(ar, new object[] { 64, 64, true }) as List<Image>);
			}
			catch(Exception) { m_lStdHighRes = null; }
			return m_lStdHighRes;
		}

		private static Image ResizeHq(Image src, int px)
		{
			Bitmap bmp = new Bitmap(px, px);
			if(src == null) return bmp;
			using(Graphics g = Graphics.FromImage(bmp))
			{
				g.Clear(Color.Transparent);
				g.InterpolationMode = InterpolationMode.HighQualityBicubic;
				g.SmoothingMode = SmoothingMode.HighQuality;
				g.PixelOffsetMode = PixelOffsetMode.HighQuality;
				g.CompositingQuality = CompositingQuality.HighQuality;
				g.DrawImage(src, new Rectangle(0, 0, px, px));
			}
			return bmp;
		}

		private T FindControl<T>(string strName) where T : Control
		{
			Control[] v = m_mf.Controls.Find(strName, true);
			foreach(Control c in v)
			{
				T t = c as T;
				if(t != null) return t;
			}
			return null;
		}
	}

	internal sealed class AboutBigIconsForm : Form
	{
		internal const string RepoUrl = "https://github.com/MrJoelPt/BigIcons";
		internal const string CreatedDate = "2026-12-20";

		private static readonly Color Accent = Color.FromArgb(0x3F, 0x7F, 0xE0);
		private static readonly Color AccentDark = Color.FromArgb(0x1C, 0x3F, 0x8F);
		private static readonly Color Muted = Color.FromArgb(0x6B, 0x78, 0x86);

		public AboutBigIconsForm()
		{
			Text = "About BigIcons";
			FormBorderStyle = FormBorderStyle.FixedDialog;
			MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
			StartPosition = FormStartPosition.CenterParent;
			AutoScaleMode = AutoScaleMode.Dpi;
			AutoScaleDimensions = new SizeF(96F, 96F);
			ClientSize = new Size(380, 430);
			BackColor = Color.FromArgb(0xF7, 0xF8, 0xFA);
			Font = new Font("Segoe UI", 9F);
			KeyPreview = true;
			KeyDown += delegate(object s, KeyEventArgs e) { if(e.KeyCode == Keys.Escape) Close(); };

			PictureBox logo = new PictureBox();
			logo.Size = new Size(96, 96);
			logo.Location = new Point((ClientSize.Width - 96) / 2, 20);
			logo.Image = DrawLogo(96);
			Controls.Add(logo);

			Label title = new Label();
			title.Text = "BigIcons";
			title.Font = new Font("Segoe UI Semibold", 17F);
			title.TextAlign = ContentAlignment.MiddleCenter;
			title.SetBounds(0, 124, ClientSize.Width, 36);
			Controls.Add(title);

			Version v = typeof(AboutBigIconsForm).Assembly.GetName().Version;
			Label ver = new Label();
			ver.Text = "Version " + v.Major + "." + v.Minor;
			ver.ForeColor = Color.FromArgb(0x2E, 0x8B, 0x57);
			ver.Font = new Font("Segoe UI", 10F);
			ver.TextAlign = ContentAlignment.MiddleCenter;
			ver.SetBounds(0, 160, ClientSize.Width, 22);
			Controls.Add(ver);

			Panel card = new Panel();
			card.BackColor = Color.White;
			card.SetBounds(20, 194, ClientSize.Width - 40, 112);
			card.Paint += delegate(object s, PaintEventArgs e)
			{
				using(Pen p = new Pen(Color.FromArgb(0xE1, 0xE5, 0xEA)))
					e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
			};
			Controls.Add(card);

			string strPath = typeof(AboutBigIconsForm).Assembly.Location;
			AddRow(card, 0, "Developer", "MrJoelPt", null);
			AddRow(card, 1, "Created", CreatedDate, null);
			AddRow(card, 2, "Repository", "github.com/MrJoelPt/BigIcons", RepoUrl);
			AddRow(card, 3, "Plugin", strPath, null);

			int bw = 104, bh = 32, gap = 10, y = 324;
			int x0 = (ClientSize.Width - (3 * bw + 2 * gap)) / 2;

			Button bGit = MakeButton("GitHub", x0, y, bw, bh, false);
			bGit.Click += delegate(object s, EventArgs e) { OpenUrl(RepoUrl); };
			Button bFolder = MakeButton("Plugin folder", x0 + bw + gap, y, bw, bh, false);
			bFolder.Click += delegate(object s, EventArgs e)
			{
				try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + strPath + "\""); }
				catch(Exception) { }
			};
			Button bClose = MakeButton("Close", x0 + 2 * (bw + gap), y, bw, bh, true);
			bClose.Click += delegate(object s, EventArgs e) { Close(); };
			AcceptButton = bClose; CancelButton = bClose;

			Label foot = new Label();
			foot.Text = "made by MrJoelPt \u2764";
			foot.ForeColor = Muted;
			foot.TextAlign = ContentAlignment.MiddleCenter;
			foot.SetBounds(0, 380, ClientSize.Width, 22);
			Controls.Add(foot);

			Label copy = new Label();
			copy.Text = "\u00A9 2026 MrJoelPt";
			copy.ForeColor = Muted;
			copy.Font = new Font("Segoe UI", 8F);
			copy.TextAlign = ContentAlignment.MiddleCenter;
			copy.SetBounds(0, 400, ClientSize.Width, 18);
			Controls.Add(copy);
		}

		private void AddRow(Panel card, int i, string strKey, string strVal, string strUrl)
		{
			int y = 10 + i * 24;
			Label k = new Label();
			k.Text = strKey; k.ForeColor = Muted; k.AutoSize = false;
			k.SetBounds(14, y, 86, 20);
			card.Controls.Add(k);

			Label val;
			if(strUrl != null)
			{
				LinkLabel ll = new LinkLabel();
				ll.LinkColor = Accent; ll.ActiveLinkColor = AccentDark;
				ll.LinkBehavior = LinkBehavior.HoverUnderline;
				ll.LinkClicked += delegate(object s, LinkLabelLinkClickedEventArgs e) { OpenUrl(strUrl); };
				val = ll;
			}
			else val = new Label();
			val.Text = strVal; val.AutoSize = false; val.AutoEllipsis = true;
			val.SetBounds(104, y, card.Width - 118, 20);
			card.Controls.Add(val);
			if(strUrl == null && strVal.Length > 30)
			{
				ToolTip tt = new ToolTip();
				tt.SetToolTip(val, strVal);
			}
		}

		private Button MakeButton(string strText, int x, int y, int w, int h, bool bPrimary)
		{
			Button b = new Button();
			b.Text = strText;
			b.SetBounds(x, y, w, h);
			b.FlatStyle = FlatStyle.Flat;
			b.Cursor = Cursors.Hand;
			if(bPrimary)
			{
				b.BackColor = Accent; b.ForeColor = Color.White;
				b.FlatAppearance.BorderColor = AccentDark;
				b.Font = new Font("Segoe UI Semibold", 9F);
			}
			else
			{
				b.BackColor = Color.White; b.ForeColor = Color.FromArgb(0x14, 0x21, 0x2E);
				b.FlatAppearance.BorderColor = Color.FromArgb(0xD0, 0xD6, 0xDD);
			}
			Controls.Add(b);
			return b;
		}

		private static void OpenUrl(string strUrl)
		{
			try { System.Diagnostics.Process.Start(strUrl); }
			catch(Exception) { }
		}

		private static GraphicsPath RoundRect(RectangleF r, float rad)
		{
			GraphicsPath gp = new GraphicsPath();
			float d = rad * 2;
			gp.AddArc(r.X, r.Y, d, d, 180, 90);
			gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
			gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
			gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
			gp.CloseFigure();
			return gp;
		}

		// Logo: blue tile, one big icon square plus three small ones (big vs small icons)
		internal static Bitmap DrawLogo(int px)
		{
			Bitmap bmp = new Bitmap(px, px);
			using(Graphics g = Graphics.FromImage(bmp))
			{
				g.SmoothingMode = SmoothingMode.AntiAlias;
				float s = px / 128f;
				RectangleF tile = new RectangleF(4 * s, 4 * s, 120 * s, 120 * s);
				using(GraphicsPath gp = RoundRect(tile, 26 * s))
				using(LinearGradientBrush br = new LinearGradientBrush(tile, Accent, AccentDark, 90f))
					g.FillPath(br, gp);

				using(GraphicsPath big = RoundRect(new RectangleF(18 * s, 18 * s, 62 * s, 62 * s), 12 * s))
				using(SolidBrush w = new SolidBrush(Color.White))
					g.FillPath(w, big);
				using(GraphicsPath inner = RoundRect(new RectangleF(30 * s, 30 * s, 38 * s, 38 * s), 8 * s))
				using(SolidBrush y = new SolidBrush(Color.FromArgb(0xFF, 0xC4, 0x00)))
					g.FillPath(y, inner);

				float[][] smalls = new float[][] {
					new float[] { 90, 18 }, new float[] { 90, 52 }, new float[] { 18, 90 },
					new float[] { 52, 90 }, new float[] { 90, 90 } };
				using(SolidBrush w2 = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
				foreach(float[] p in smalls)
					using(GraphicsPath sm = RoundRect(new RectangleF(p[0] * s, p[1] * s, 22 * s, 22 * s), 5 * s))
						g.FillPath(w2, sm);
			}
			return bmp;
		}
	}
}
