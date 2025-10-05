using NewTek.NDI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace NdiRouterApp
{
    public class SrcInfo
    {


        public SrcSetting Setting { get; set; } = new SrcSetting();

        public Source Source { get; set; } = null;

        public bool IsSetSrc { get; set; } = false;

        public bool IsSelected { get; set; } = false;

        public SrcInfo(SrcSetting setting) 
        {
            Setting = setting;
            Source = null;
            IsSetSrc = false;
            IsSelected = false;
        }

        public void FindSource(Source source)
        {
            this.Source = source;
            IsSetSrc = true;
        }

        public void Selected()
        {
            IsSelected = true;
        }

        public void UnSelected()
        {
            IsSelected = false;
        }
    }
}
