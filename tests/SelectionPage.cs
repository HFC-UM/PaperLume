// A local, read-only fixture for manual selection and screenshot tests.
using System;
using System.Drawing;
using System.Windows.Forms;
class SelectionPage {
    [STAThread]static void Main(){
        Application.EnableVisualStyles();
        using(var f=new Form{Text="PaperLume · Selection test",WindowState=FormWindowState.Maximized,BackColor=Color.White}){
            var text=new TextBox{Multiline=true,ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=Color.White,Font=new Font("Georgia",18),
                Text="A larger sample size reduces the standard error of the mean.\r\n\r\nThe receiver samples the signal at a frequency of 500 Hz.\r\n\r\nEach measurement is independent of the previous one.",
                Location=new Point(55,82),Size=new Size(1020,360)};
            f.Controls.Add(text);
            f.Shown+=delegate{text.Select();text.Select(0,text.Lines[0].Length);};
            Application.Run(f);
        }
    }
}
