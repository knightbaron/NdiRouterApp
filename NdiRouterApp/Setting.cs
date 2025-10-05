using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Serialization;

namespace NdiRouterApp
{
    [XmlType("Setting")]
    public class Setting
    {
        /// <summary>送出名称</summary>
        [XmlElement("DstName")]
        public string DstName { get; set; } = string.Empty;

        /// <summary>素材設定一覧</summary>
        [XmlElement("SrcSetting")]
        public List<SrcSetting> SrcSetting { get; set; } = new List<SrcSetting>();

        ///// <summary>NDI表示有無</summary>
        //[XmlElement("IsDisplayOutPut")]
        //public bool IsDisplayOutPut { get; set; } = false;

        /// <summary>デフォルトセレクトリソースインデックス</summary>
        [XmlElement("DefaultIndex")]
        public int DefaultIndex { get; set; } = 0;

        /// <summary>制御用IPアドレス</summary>
        [XmlElement("IpAddr")]
        public string IpAddr { get; set; } = String.Empty;

        /// <summary>制御用ポート番号</summary>
        [XmlElement("PortNo")]
        public int PortNo { get; set; } = 0;
    }

    [XmlType("SrcSetting")]
    public class SrcSetting
    {
        /// <summary>リソース名称</summary>
        [XmlElement("ResourceName")]
        public string ResourceName { get; set; } = String.Empty;

        /// <summary>表示名称</summary>
        [XmlElement("DisplayName")]
        public string DisplayName { get; set; } = String.Empty;

        /// <summary>Xpt番号</summary>
        [XmlElement("Xpt")]
        public string Xpt { get; set; } = String.Empty;
    }



}
