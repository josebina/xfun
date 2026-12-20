using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace TalkTimer
{
    internal sealed class Preferences : Form
    {
        readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        TableLayoutPanel page;
        public Options Value;
        public bool Restart;

        void Tab(string name)
        {
            var tab = new TabPage(name) { BackColor = Color.White, Padding = new Padding(12) };
            tabs.TabPages.Add(tab);
            page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,46));
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,54));
            tab.Controls.Add(page);
        }
        void Row(string text, Control c)
        {
            int row = page.RowCount++;
            page.RowStyles.Add(new RowStyle(SizeType.Absolute,41));
            page.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left },0,row);
            c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            page.Controls.Add(c,1,row);
        }
        NumericUpDown Number(string title,int value,int min,int max,Action<int> set)
        {
            var n = new NumericUpDown { Minimum=min,Maximum=max,Value=Math.Max(min,Math.Min(max,value)) };
            n.ValueChanged += delegate { set((int)n.Value); };
            Row(title,n);
            return n;
        }
        void Check(string title, bool value, Action<bool> set)
        {
            var c = new CheckBox { Text="启用", Checked=value };
            c.CheckedChanged += delegate { set(c.Checked); };
            Row(title,c);
        }
        void Choice(string title,string[] choices,int index,Action<int> set)
        {
            var c = new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList };
            c.Items.AddRange(choices);
            c.SelectedIndex = index;
            c.SelectedIndexChanged += delegate { set(c.SelectedIndex); };
            Row(title,c);
        }
        public Preferences(Options source, bool hasTalk)
        {
            var o = Value = source.Copy();
            Text = "演讲计时器  ·  设置";
            Font = new Font("Microsoft YaHei UI",10);
            AutoScaleDimensions = new SizeF(96,96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(568,502);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            var bottom = new FlowLayoutPanel { Dock=DockStyle.Bottom,Height=50,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(6) };
            var save = new Button { Text="保存", Width=90,Height=32,DialogResult=DialogResult.OK };
            var cancel = new Button { Text="取消", Width=90,Height=32,DialogResult=DialogResult.Cancel };
            bottom.Controls.Add(save); bottom.Controls.Add(cancel);
            if (hasTalk)
            {
                var again = new CheckBox { Text="保存后立即重新计时",AutoSize=true,Margin=new Padding(5,8,10,0) };
                again.CheckedChanged += delegate { Restart=again.Checked; };
                bottom.Controls.Add(again);
            }
            Controls.Add(tabs); Controls.Add(bottom);
            AcceptButton = save; CancelButton = cancel;
            Tab("演讲");
            var minutes = Number("时长（分钟）",o.Duration/60,0,999,v=>o.Duration=v*60+o.Duration%60);
            var seconds = Number("另加秒数",o.Duration%60,0,59,v=>o.Duration=o.Duration/60*60+v);
            Choice("常用时长",new[]{"自定义","3 分钟","5 分钟","8 分钟","10 分钟","15 分钟","20 分钟","30 分钟","45 分钟"},0,
                i=>{ if (i>0) { minutes.Value=new[]{0,3,5,8,10,15,20,30,45}[i]; seconds.Value=0; } });
            Choice("退出放映期间",new[]{"连续计时","暂停，重放时继续"},o.PauseAway?1:0,i=>o.PauseAway=i==1);
            Number("恢复时限（秒，0 不限）",o.Limit,0,86400,v=>o.Limit=v);
            Check("自动识别（关闭清除各轮）",o.Auto,v=>o.Auto=v);
            Check("编辑时显示待命窗口",o.Standby,v=>o.Standby=v);
            Check("登录 Windows 时启动",o.Login,v=>o.Login=v);
            Tab("窗口");
            Choice("显示位置",new[]{"当前放映屏幕","仅演讲者屏幕","放映屏与演讲者屏","指定显示器"},(int)o.Target,i=>o.Target=(Target)i);
            var devices = Screen.AllScreens.Select(s=>s.DeviceName).ToArray();
            if (!devices.Contains(o.Device)) o.Device=Screen.PrimaryScreen.DeviceName;
            Choice("指定显示器",devices,Array.IndexOf(devices,o.Device),i=>o.Device=devices[i]);
            Number("窗口宽度（逻辑像素）",o.Width,128,800,v=>o.Width=v);
            Number("字号（像素，自动适配）",o.Font,16,300,v=>o.Font=v);
            Number("水平位置（%）",(int)Math.Round(o.X*100),0,100,v=>o.X=v/100.0);
            Number("垂直位置（%）",(int)Math.Round(o.Y*100),0,100,v=>o.Y=v/100.0);
            Tab("避让");
            Choice("放映时避让文字",new[]{"就近移位，没空位则淡显","只降低不透明度","关闭"},(int)o.Avoid,i=>o.Avoid=(Avoidance)i);
            Choice("自动移位过渡",new[]{"直接切换","淡出，隐藏 1 秒，淡入","淡出，隐藏 2 秒，淡入"},
                Math.Max(0,Math.Min(2,o.MoveGapSeconds)),i=>o.MoveGapSeconds=i);
            Check("翻页后原位置空白则回位",o.ReturnHome,v=>o.ReturnHome=v);
            Check("本地检测放映画面边缘",o.LocalScan,v=>o.LocalScan=v);
            Tab("透明度");
            Check("底板与数字分层显示",o.SplitAlpha,v=>o.SplitAlpha=v);
            Number("常规底板不透明度（%）",o.Panel,1,100,v=>o.Panel=v);
            Number("常规数字不透明度（%）",o.Ink,5,100,v=>o.Ink=v);
            Number("遮挡时最低底板（%）",o.MinPanel,1,100,v=>o.MinPanel=v);
            Number("遮挡时最低数字（%）",o.MinInk,5,100,v=>o.MinInk=v);
            Number("未分层时整体（%）",o.Opacity,10,100,v=>o.Opacity=v);
            Number("未分层时遮挡（%）",o.FadeOpacity,5,100,v=>o.FadeOpacity=v);
            Tab("提醒");
            Number("间隔（分钟，0 关闭）",o.Interval/60,0,120,v=>o.Interval=v*60);
            Number("高亮持续（秒）",o.Pulse,0,59,v=>o.Pulse=v);
            Number("黄色提醒（剩余秒数）",o.Warn,0,86400,v=>o.Warn=v);
            Number("红色提醒（剩余秒数）",o.Critical,0,86400,v=>o.Critical=v);
            Check("到时播放一次系统提示音",o.Chime,v=>o.Chime=v);
            Choice("时间到后",new[]{"继续显示超时","停留在 00:00"},o.HoldZero?1:0,i=>o.HoldZero=i==1);
            FormClosing += (s,e)=>{
                if (DialogResult != DialogResult.OK) return;
                if (o.Duration==0 || (o.Warn>0 && o.Critical>o.Warn))
                {
                    e.Cancel=true;
                    Text = o.Duration==0 ? "请输入大于零的演讲时长" : "红色提醒秒数不能大于黄色提醒";
                }
            };
        }
    }
}
