using NdiRouterApp.Properties;
using NewTek;
using NewTek.NDI;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace NdiRouterApp
{
    /// <summary>
    /// MainWindow.xaml の相互作用ロジック
    /// </summary>
    public partial class MainWindow : Window
    {
        /// <summary>初期化状態</summary>
        private bool IsAppInitialized = false;

        /// <summary>NDI初期化状態</summary>
        private bool _ndiInitialized = false;

        /// <summary>設定</summary>
        private static Setting mSetting = null;

        /// <summary>終了用Queue</summary>
        private ConcurrentQueue<bool> EndAppQueue = new ConcurrentQueue<bool>();

        /// <summary>リソース情報</summary>
        private List<SrcInfo> SRC_INFO = new List<SrcInfo>();

        #region NDI名称検索
        /// <summary>NDI名称検索スレッド</summary>
        Thread FindThread = null;
        #endregion

        #region NDIルーティング
        private String[] _groups = null;
        private IntPtr _routingInstancePtr = IntPtr.Zero;
        #endregion

        #region NDI表示
        private Thread RecvThread = null;
        IntPtr _recvInstancePtr = IntPtr.Zero;
        private string _recvName = String.Empty;
        private bool IsRecvActivate = false;
        #endregion

        #region 制御用UDP
        private Thread UdpThread = null;
        private UdpClient UdpClient = null;
        #endregion

        #region UI
        private Brush UNSELECTED_COLOR = new SolidColorBrush(Color.FromRgb(135, 206, 235));
        private Brush SELECTED_COLOR = new SolidColorBrush(Color.FromRgb(255, 69, 0));
        private Brush NOSETTING_COLOR = new SolidColorBrush(Color.FromRgb(211, 211, 211));
        #endregion

        #region ログ
        /// <summary>ログ</summary>
        private static LogLib mLog = null;
        #endregion

        public MainWindow()
        {
            InitializeComponent();
        }

        #region 初期化
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            IsAppInitialized = Init();
            if (!IsAppInitialized)
            {
                this.Close();
                return;
            }
        }

        private bool Init()
        {
            try
            {
                mLog = new LogLib();
                string DirLog = "Log/";
                if (!Directory.Exists(DirLog))
                {
                    Directory.CreateDirectory(DirLog);
                }
                if (!mLog.Init(DirLog, "AppLog"))
                {
                    MessageBox.Show("ログの初期化に失敗しました。", "初期化エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                    return false;
                }

                mSetting = new Setting();
                mSetting = (Setting)XmlFileTool.XmlFileRead("AppSetting.xml", mSetting);
                if (mSetting == null)
                {
                    MessageBox.Show("アプリ設定ファイルの読み込みに失敗しました。", "初期化エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                    return false;
                }

                if (mSetting.SrcSetting.Count <= 0)
                {
                    MessageBox.Show("リソースが設定されていません。", "初期化エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                    return false;
                }
                //最大リソース
                else if (mSetting.SrcSetting.Count > 4)
                {
                    MessageBox.Show("リソース数が超過しています。", "初期化エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                    return false;
                }

                _ndiInitialized = NDIlib.initialize();
                if (!_ndiInitialized)
                {
                    LogWrite("Cannot run NDI");
                    MessageBox.Show("NDIの初期化に失敗しました。", "初期化エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                    return false;
                }

                //SRC Button
                List<CustomButton> BUTTON_LIST = new List<CustomButton>();
                BUTTON_LIST.Add(Src1_Button);
                BUTTON_LIST.Add(Src2_Button);
                BUTTON_LIST.Add(Src3_Button);
                BUTTON_LIST.Add(Src4_Button);

                //リソース設定
                SRC_INFO = new List<SrcInfo>();
                for (int i = 0; i < 4; i++)
                {
                    //設定あり
                    if (i < mSetting.SrcSetting.Count)
                    {
                        SrcInfo info = new SrcInfo(mSetting.SrcSetting[i]);
                        SRC_INFO.Add(info);
                        BUTTON_LIST[i].Content = mSetting.SrcSetting[i].DisplayName;
                    }
                    //設定なし
                    else
                    {
                        //無効
                        BUTTON_LIST[i].IsEnabled = false;
                        BUTTON_LIST[i].Background = NOSETTING_COLOR;
                    }
                }

                //if (mSetting.IsDisplayOutPut)
                //{
                //    string computerName = System.Net.Dns.GetHostName();
                //    _recvName = String.Format("{0} ({1})",computerName,mSetting.DstName);

                //    OutputExist_Label.Content = "未受信";
                //}
                //else
                //{
                //    //検索終了させるために変更
                //    IsRecvActivate = true;
                //}
                //検索終了させるために変更
                IsRecvActivate = true;

                if ((mSetting.IpAddr != String.Empty) && (mSetting.PortNo > 0) && (mSetting.PortNo <= 65535))
                {
                    try
                    {
                        if (IPAddress.TryParse(mSetting.IpAddr, out IPAddress address))
                        {
                            IPEndPoint EndPoint = new IPEndPoint(address, mSetting.PortNo);
                            UdpClient = new UdpClient(EndPoint);

                            UdpThread = new Thread(new ThreadStart(UdpRecvThreadProc));
                            UdpThread.Start();

                            ControlUdp_Label.Content = "可能";
                            UdpIpAddr_Label.Content = mSetting.IpAddr;
                            UdpPortNo_Label.Content = mSetting.PortNo;
                        }
                        else
                        {
                            LogWrite("Invalid IpAddr Setting");
                            MessageBox.Show("IPアドレスが不正です。", "初期化エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                            return false;
                        }
                    }
                    catch (Exception e)
                    {
                        LogWrite("UdpSocket Create Exception\n{0}", e.ToString());
                        MessageBox.Show("Udpの初期化に失敗しました。", "初期化エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                        return false;
                    }
                }

                Dst_Label.Content = mSetting.DstName;

                //NDIリソース検索スレッド起動
                FindThread = new Thread(new ThreadStart(FindThreadProc));
                FindThread.Start();

                LogWrite("Initialize Success");
                return true;
            }
            catch(Exception e)
            {
                LogWrite("Init Exception\n{0}", e.ToString());
                MessageBox.Show("初期化にて例外が発生しました。");
                return false;
            }
        }
        #endregion


        #region　終了
        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (IsAppInitialized)
            {
                MessageBoxResult res = MessageBox.Show("アプリケーションを終了しますか？", "終了確認", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (res != MessageBoxResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
            }
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            End();
        }

        private void End()
        {
            try
            {
                LogWrite("End Accept");
                EndAppQueue.Enqueue(true);
                Task.Delay(200).Wait();

                try
                {
                    if (UdpThread != null)
                    {
                        UdpThread.Abort();
                    }
                }
                catch { }

                try
                {
                    if (UdpClient != null)
                    {
                        UdpClient.Close();
                        UdpClient.Dispose();
                    }
                }
                catch { }

                try
                {
                    if (FindThread != null)
                    {
                        FindThread.Abort();
                    }
                }
                catch { }

                try
                {
                    if (RecvThread != null)
                    {
                        RecvThread.Abort();
                    }
                }
                catch { }

                // Destroy the receiver
                if (_recvInstancePtr != IntPtr.Zero)
                {
                    NDIlib.recv_destroy(_recvInstancePtr);
                    _recvInstancePtr = IntPtr.Zero;
                }

                if (_routingInstancePtr != IntPtr.Zero)
                    NDIlib.routing_clear(_routingInstancePtr);

                if (_routingInstancePtr != IntPtr.Zero)
                {
                    NDIlib.routing_destroy(_routingInstancePtr);
                    _routingInstancePtr = IntPtr.Zero;
                }

                try
                {
                    if (mLog != null)
                    {
                        mLog.End();
                    }
                }
                catch { }
            }
            catch(Exception e)
            {

            }
        }

        #endregion


        #region リソース検索
        /// <summary>
        /// NDIリソース名称検索スレッド
        /// </summary>
        private void FindThreadProc()
        {
            LogWrite("FindThreadProc Activate");

            #region 初期化
            IntPtr groupsPtr = IntPtr.Zero;

            IntPtr extraIpsPtr = IntPtr.Zero;

            // how we want our find to operate
            NDIlib.find_create_t findDesc = new NDIlib.find_create_t()
            {
                // optional IntPtr to a UTF-8 string. See above.
                p_groups = groupsPtr,

                // also the ones on this computer - useful for debugging
                show_local_sources = true,

                // optional IntPtr to a UTF-8 string. See above.
                p_extra_ips = extraIpsPtr

            };

            // create our find instance
            IntPtr _findInstancePtr = NDIlib.find_create_v2(ref findDesc);

            // free our UTF-8 buffer if we created one
            if (groupsPtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(groupsPtr);
            }

            if (extraIpsPtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(extraIpsPtr);
            }

            // did it succeed?
            System.Diagnostics.Debug.Assert(_findInstancePtr != IntPtr.Zero, "Failed to create NDI find instance.");

            #endregion

            #region NDIリソース検索
            try
            {
                List<Source> ResourceList = new List<Source>();
                bool IsExsit = false;

                // Run for End
                while (EndAppQueue.IsEmpty)
                {
                    //すべてのリソースを検索済み、
                    if (IsAllResourceRecvStarted())
                    {
                        LogWrite("All Resource RecvStarted so Close Find Thread");
                        break;
                    }

                    //NDI未受信

                    // Wait up till 5 seconds to check for new sources to be added or removed
                    if (!NDIlib.find_wait_for_sources(_findInstancePtr, 5000))
                    {
                        //新規NDIリソースなし

                        // No new sources added !
                        //Console.WriteLine("No change to the sources found.");
                    }

                    else
                    {
                        //新規NDIリソースあり

                        // Get the updated list of sources
                        uint numSources = 0;
                        IntPtr p_sources = NDIlib.find_get_current_sources(_findInstancePtr, ref numSources);


                        // if sources == 0, then there was no change, keep your list
                        if (numSources > 0)
                        {
                            // the size of an NDIlib_source_t, for pointer offsets
                            int SourceSizeInBytes = Marshal.SizeOf(typeof(NDIlib.source_t));

                            // convert each unmanaged ptr into a managed NDIlib_source_t
                            for (int i = 0; i < numSources; i++)
                            {
                                // source ptr + (index * size of a source)
                                IntPtr p = IntPtr.Add(p_sources, (i * SourceSizeInBytes));

                                // marshal it to a managed source and assign to our list
                                NDIlib.source_t src = (NDIlib.source_t)Marshal.PtrToStructure(p, typeof(NDIlib.source_t));

                                // .Net doesn't handle marshaling UTF-8 strings properly
                                String name = UTF.Utf8ToString(src.p_ndi_name);

                                //Debug.Print("ResourceName : {0}", name);

                                IsExsit = false;
                                for (int s = 0; s < ResourceList.Count; s++)
                                {
                                    if (ResourceList[s].Name == name)
                                    {
                                        IsExsit = true;
                                        break;
                                    }
                                }

                                //新規NDIリソース
                                if (!IsExsit)
                                {
                                    LogWrite("New Resourse Conform : [{0}]", name);
                                    Source NewSource = new Source(src);
                                    ResourceList.Add(NewSource);
                                }
                            }
                        }
                    }

                    if (ResourceList.Count > 0)
                    {
                        foreach (Source src in ResourceList)
                        {
                            //リソース
                            for (int index = 0; index < SRC_INFO.Count; index++)
                            {
                                if (SRC_INFO[index].Setting.ResourceName == src.Name)
                                {
                                    if (SRC_INFO[index].IsSetSrc == false)
                                    {
                                        LogWrite("Find Setting Resource (Name={0} ,Xpt={1})", src.Name, SRC_INFO[index].Setting.Xpt);
                                        Source source = new Source(src);
                                        SRC_INFO[index].FindSource(source);

                                        SrcButtonUpdate(index,false);

                                        if (mSetting.DefaultIndex == index)
                                        {
                                            XptUpdate(index);
                                        }
                                    }
                                }
                            }

                            ////受信表示
                            //if (mSetting.IsDisplayOutPut)
                            //{
                            //    if (String.Compare(_recvName, src.Name, true) == 0)
                            //    {
                            //        LogWrite("My OutPut Resoure Find");

                            //        //受信処理が遅いため廃止
                            //        //IsRecvActivate = Connect(src);

                            //        string computerName = System.Net.Dns.GetHostName();
                            //        String UriString = String.Format("ndi://{0}/{1}", computerName, mSetting.DstName);
                            //        Uri SourceUri;
                            //        if (Uri.TryCreate(UriString, UriKind.Absolute, out SourceUri))
                            //        {
                            //            Dispatcher.BeginInvoke(new Action(() =>
                            //            {
                            //                Output_MediaElement.Source = SourceUri;
                            //            }));
                            //            IsRecvActivate = true;
                            //        }
                            //        else
                            //        {
                            //            LogWrite("Fail to Create DstUri");
                            //            IsRecvActivate = false;
                            //        }
                            //    }
                            //}
                        }
                    }
                }
            }
            catch (Exception e)
            {
                if (EndAppQueue.IsEmpty)
                {
                    LogWrite("FindThreadProc Exception\n{0}", e.ToString());
                }
            }
            finally
            {
                #region 終了処理
                try
                {
                    // Destroy the NDI find instance
                    NDIlib.find_destroy(_findInstancePtr);

                    LogWrite("NDI Finder Destroy Success");
                }
                catch (Exception e)
                {
                    LogWrite("NDI Finder Destroy Exception\n{0}", e.ToString());
                }
                #endregion
            }
            #endregion

            LogWrite("FindThreadProc End");
        }

        private bool IsAllResourceRecvStarted()
        {
            if (!IsRecvActivate) { return false; }

            bool isRecvThreadActive = true;
            foreach (SrcInfo info in SRC_INFO)
            {
                if (!info.IsSetSrc)
                {
                    isRecvThreadActive = false;
                }
            }

            return isRecvThreadActive;
        }

        #endregion


        #region NDIルーティング

        private void ClearRouting()
        {
            if (_routingInstancePtr != IntPtr.Zero)
                NDIlib.routing_clear(_routingInstancePtr);
        }


        private bool UpdateRouting(Source source)
        {
            try
            {
                if (_routingInstancePtr != IntPtr.Zero)
                {
                    NDIlib.routing_destroy(_routingInstancePtr);
                    _routingInstancePtr = IntPtr.Zero;
                }

                // Sanity check
                if (source == null || String.IsNullOrEmpty(source.Name))
                {
                    LogWrite("Source None");
                    return false;
                }

                // .Net interop doesn't handle UTF-8 strings, so do it manually
                // These must be freed later
                IntPtr sourceNamePtr = UTF.StringToUtf8(mSetting.DstName);

                IntPtr groupsNamePtr = IntPtr.Zero;

                // make a flat list of groups if needed
                if (_groups != null)
                {
                    StringBuilder flatGroups = new StringBuilder();
                    foreach (String group in _groups)
                    {
                        flatGroups.Append(group);
                        if (group != _groups.Last())
                        {
                            flatGroups.Append(',');
                        }
                    }

                    groupsNamePtr = UTF.StringToUtf8(flatGroups.ToString());
                }

                // Create an NDI routing description
                NDIlib.routing_create_t createDesc = new NDIlib.routing_create_t()
                {
                    p_ndi_name = sourceNamePtr,
                    p_groups = groupsNamePtr
                };

                // create the NDI routing instance
                _routingInstancePtr = NDIlib.routing_create(ref createDesc);

                // free the strings we allocated
                Marshal.FreeHGlobal(sourceNamePtr);
                Marshal.FreeHGlobal(groupsNamePtr);

                // did it succeed?
                if (_routingInstancePtr == IntPtr.Zero)
                {
                    throw new InvalidOperationException("Failed to create routing instance.");
                }

                // a source_t to describe the source to connect to.
                NDIlib.source_t source_t = new NDIlib.source_t()
                {
                    p_ndi_name = UTF.StringToUtf8(source.Name)
                };

                if (!NDIlib.routing_change(_routingInstancePtr, ref source_t))
                {
                    // free the memory we allocated with StringToUtf8
                    Marshal.FreeHGlobal(source_t.p_ndi_name);
                    throw new InvalidOperationException("Failed to change routing.");
                }

                // free the memory we allocated with StringToUtf8
                Marshal.FreeHGlobal(source_t.p_ndi_name);

                LogWrite("UpdateRouting Success");
                return true;
            }
            catch (InvalidOperationException e)
            {
                LogWrite(e.Message);
                return false;
            }
            catch (Exception e)
            {
                LogWrite("UpdateRouting Exception\n{0}", e.ToString());
                return false;
            }
        }

        #endregion


        #region Xpt変更

        private void SrcSelect_Click(object sender, RoutedEventArgs e)
        {
            // senderをButton型にキャストする
            Button clickedButton = sender as Button;

            // Buttonオブジェクトが取得できたらTagプロパティにアクセスする
            if (clickedButton != null && clickedButton.Tag != null)
            {
                string tagValue = clickedButton.Tag.ToString();
                if (int.TryParse(tagValue, out int index))
                {
                    LogWrite("Click Index={0}", index);
                    XptUpdate(index);
                }
            }
        }

        /// <summary>
        /// Xpt変更
        /// </summary>
        /// <param name="index"></param>
        private bool XptUpdate(int index)
        {
            try
            {
                LogWrite("XptUpdate Accept (Index : {0})", index);
                
                //情報確認
                if ((index < 0) | (index >= SRC_INFO.Count))
                {
                    LogWrite("Invalid Index Selected");
                    return false;
                }

                if (!SRC_INFO[index].IsSetSrc)
                {
                    LogWrite("Resource Is Not Finded");
                    return false;
                }

                //すでに選択済み
                if (SRC_INFO[index].IsSelected)
                {
                    LogWrite("This Resource is Already Selected");
                    return false;
                }

                //ルーティング変更
                if (!UpdateRouting(SRC_INFO[index].Source))
                {
                    LogWrite("Fail to Change Routing");
                    return false;
                }

                //変更成功

                for (int i = 0;i < SRC_INFO.Count;i++)
                {
                    //選択リソース
                    if (i == index)
                    {
                        SRC_INFO[i].Selected();
                        SrcButtonUpdate(i, true);

                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            SelectSrc_Label.Content = SRC_INFO[index].Setting.ResourceName;
                        }));

                    }
                    //非選択リソース
                    else
                    {
                        SRC_INFO[i].UnSelected();
                        
                        if (SRC_INFO[i].IsSetSrc)
                        {
                            SrcButtonUpdate(i, false);
                        }
                    }
                }

                return true;
            }
            catch (Exception e)
            {
                LogWrite("XptUpdate Exception\n{0}", e.ToString());
                return false;
            }
        }

        #endregion


        #region UDP受信

        private void UdpRecvThreadProc()
        {
            try
            {
                LogWrite("UdpRecvThreadProc Activate");

                while (EndAppQueue.IsEmpty)
                {
                    try
                    {
                        //データを受信する
                        System.Net.IPEndPoint remoteEP = null;
                        byte[] rcvBytes = UdpClient.Receive(ref remoteEP);

                        //データを文字列に変換する
                        string rcvMsg = System.Text.Encoding.UTF8.GetString(rcvBytes);

                        LogWrite("RECV : {0}\n(IpAddr={1},PortNo={2})"
                            , rcvMsg, remoteEP.Address, remoteEP.Port);

                        RecvAnalyze(rcvMsg);
                    }
                    catch(Exception e)
                    {
                        if (EndAppQueue.IsEmpty)
                        {
                            LogWrite("UdpRecv Exception\n{0}",e.ToString());
                        }
                    }
                }
            }
            catch (Exception e)
            {
                if (EndAppQueue.IsEmpty)
                {
                    LogWrite("UdpRecvThreadProc Exception\n{0}", e.ToString());
                }
            }

            LogWrite("UdpRecvThreadProc DeActivate");
        }

        private void RecvAnalyze(string recv)
        {
            try
            {
                string xpt = recv;
                int index = -10;
                for (int i = 0; i < SRC_INFO.Count; i++)
                {
                    if (SRC_INFO[i].Setting.Xpt == xpt)
                    {
                        index = i;
                        break;
                    }
                }

                if (index < 0)
                {
                    LogWrite("Not Register Xpt (Xpt={0})",xpt);
                    return;
                }

                LogWrite("UdpControl Index={0}", index);
                XptUpdate(index);
            }
            catch(Exception e)
            {
                LogWrite("RecvAnalyze Exception\n{0}", e.ToString());
            }
        }

        #endregion


        #region NDI受信(現在廃止中）

        private bool Connect(Source source)
        {
            try
            {
                LogWrite("Connect Accept");

                // Sanity
                if (source == null || String.IsNullOrEmpty(source.Name))
                {
                    LogWrite("Source Name is NULL");
                    return false;
                }
                NDIlib.source_t source_t = new NDIlib.source_t()
                {
                    p_ndi_name = UTF.StringToUtf8(source.Name)
                };

                // make a description of the receiver we want
                NDIlib.recv_create_v3_t recvDescription = new NDIlib.recv_create_v3_t()
                {
                    source_to_connect_to = source_t,
                    color_format = NDIlib.recv_color_format_e.recv_color_format_BGRX_BGRA,
                    bandwidth = NDIlib.recv_bandwidth_e.recv_bandwidth_highest,
                    allow_video_fields = false,
                    p_ndi_recv_name = UTF.StringToUtf8(_recvName)
                };

                _recvInstancePtr = NDIlib.recv_create_v3(ref recvDescription);

                Marshal.FreeHGlobal(source_t.p_ndi_name);
                Marshal.FreeHGlobal(recvDescription.p_ndi_recv_name);

                if (_recvInstancePtr == IntPtr.Zero)
                {
                    LogWrite("Failed to create NDI receive instance");
                    return false;
                }
                System.Diagnostics.Debug.Assert(_recvInstancePtr != IntPtr.Zero, "Failed to create NDI receive instance.");

                if (_recvInstancePtr != IntPtr.Zero)
                {
                    string name = _recvName + "Thread";

                    RecvThread = new Thread(RecvThreadProc) { IsBackground = true, Name = name };
                    RecvThread.Start();
                }
                LogWrite("Connect Success");
                return true;
            }
            catch (Exception e)
            {
                LogWrite("Connect Exception : {0}\n", e.ToString());
                return false;
            }
        }

        private void RecvThreadProc()
        {
            //描画ビットマップ
            WriteableBitmap VideoBitmap = null;
            bool IsRecvFrame = false;

            try
            {
                LogWrite("RecvThread Activate");

                while (_recvInstancePtr != IntPtr.Zero && EndAppQueue.IsEmpty)
                {
                    try
                    {
                        // The descriptors
                        NDIlib.video_frame_v2_t videoFrame = new NDIlib.video_frame_v2_t();
                        NDIlib.audio_frame_v2_t audioFrame = new NDIlib.audio_frame_v2_t();
                        NDIlib.metadata_frame_t metadataFrame = new NDIlib.metadata_frame_t();

                        switch (NDIlib.recv_capture_v2(_recvInstancePtr, ref videoFrame, ref audioFrame, ref metadataFrame, 1000))
                        {
                            // No data
                            case NDIlib.frame_type_e.frame_type_none:
                                // No data received
                                if (IsRecvFrame)
                                {
                                    IsRecvFrame = false;
                                    //Dispatcher.BeginInvoke(new Action(() =>
                                    //{
                                    //    OutputExist_Label.Content = "未受信";
                                    //    OutputExist_Label.Visibility = Visibility.Visible;
                                    //}));
                                }
                                break;

                            // Video data
                            case NDIlib.frame_type_e.frame_type_video:

                                // if not enabled, just discard
                                // this can also occasionally happen when changing sources
                                if (videoFrame.p_data == IntPtr.Zero)
                                {
                                    // alreays free received frames
                                    NDIlib.recv_free_video_v2(_recvInstancePtr, ref videoFrame);

                                    break;
                                }

                                // get all our info so that we can free the frame
                                int yres = (int)videoFrame.yres;
                                int xres = (int)videoFrame.xres;

                                // quick and dirty aspect ratio correction for non-square pixels - SD 4:3, 16:9, etc.
                                double dpiX = 96.0 * (videoFrame.picture_aspect_ratio / ((double)xres / (double)yres));

                                int stride = (int)videoFrame.line_stride_in_bytes;
                                int bufferSize = yres * stride;

                                // We need to be on the UI thread to write to our bitmap
                                // Not very efficient, but this is just an example
                                Dispatcher.BeginInvoke(new Action(() =>
                                {
                                    // resize the writeable if needed
                                    if (VideoBitmap == null ||
                                            VideoBitmap.PixelWidth != xres ||
                                            VideoBitmap.PixelHeight != yres ||
                                            VideoBitmap.DpiX != dpiX)
                                    {
                                        VideoBitmap = new WriteableBitmap(xres, yres, dpiX, 96.0, PixelFormats.Pbgra32, null);

                                        //Output_Image.Source = VideoBitmap;
                                    }

                                    // update the writeable bitmap
                                    VideoBitmap.WritePixels(new Int32Rect(0, 0, xres, yres), videoFrame.p_data, bufferSize, stride);

                                    // free frames that were received AFTER use!
                                    // This writepixels call is dispatched, so we must do it inside this scope.
                                    NDIlib.recv_free_video_v2(_recvInstancePtr, ref videoFrame);

                                    if (!IsRecvFrame)
                                    {
                                        IsRecvFrame = true;
                                        //OutputExist_Label.Content = "受信中";
                                        //OutputExist_Label.Visibility = Visibility.Hidden;
                                    }
                                }));

                                break;

                            #region 映像以外
                            // frame settings - check for extended functionality
                            case NDIlib.frame_type_e.frame_type_status_change:
                                // check for PTZ
                                bool IsPtz = NDIlib.recv_ptz_is_supported(_recvInstancePtr);

                                // Check for recording
                                bool IsRecordingSupported = NDIlib.recv_recording_is_supported(_recvInstancePtr);

                                // Check for a web control URL
                                // We must free this string ptr if we get one.
                                IntPtr webUrlPtr = NDIlib.recv_get_web_control(_recvInstancePtr);
                                if (webUrlPtr == IntPtr.Zero)
                                {
                                    string WebControlUrl = String.Empty;
                                }
                                else
                                {
                                    //// convert to managed String
                                    //string WebControlUrl = NDIlib(webUrlPtr);

                                    // Don't forget to free the string ptr
                                    NDIlib.recv_free_string(_recvInstancePtr, webUrlPtr);
                                }

                                break;

                            // audio is beyond the scope of this example
                            case NDIlib.frame_type_e.frame_type_audio:
                                // free the frame that was received
                                NDIlib.recv_free_audio_v2(_recvInstancePtr, ref audioFrame);

                                break;

                            // Metadata
                            case NDIlib.frame_type_e.frame_type_metadata:

                                // free frames that were received
                                NDIlib.recv_free_metadata(_recvInstancePtr, ref metadataFrame);
                                break;
                                #endregion
                        }
                    }
                    catch(Exception e)
                    {
                        if (EndAppQueue.IsEmpty)
                        {

                        }
                    }
                }
            }
            catch (Exception e)
            {
                LogWrite("RecvThread Exception\n{0}", e.ToString());
            }
            finally
            {
                
            }

            LogWrite("RecvThread DeActivate");
        }

        #endregion


        #region UI更新

        private void SrcButtonUpdate(int index ,bool IsSelected)
        {
            try
            {
                Brush Color = UNSELECTED_COLOR;
                if (IsSelected) { Color = SELECTED_COLOR; }

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    switch (index)
                    {
                        case 0:
                            Src1_Button.Background = Color;
                            return;

                        case 1:
                            Src2_Button.Background = Color;
                            return;

                        case 2:
                            Src3_Button.Background = Color;
                            return;

                        case 3:
                            Src4_Button.Background = Color;
                            return;

                        default:
                            LogWrite("SrcButtonUpdate Invalid Index");
                            return;
                    }
                }));

            }
            catch { }
        }

        #endregion


        #region ログ

        /// <summary>
        /// ログ書き込み
        /// </summary>
        /// <param name="fmt"></param>
        /// <param name="args"></param>
        public static void LogWrite(string fmt, params object[] args)
        {
            try
            {
                if (fmt == null) { return; }

                if (mLog == null)
                {
                    Debug.Print(fmt, args);
                    return;
                }

                mLog.LogWrite(fmt, args);
            }
            catch (Exception e)
            {
                Debug.Print("LogWrite Exception\n{0}", e.ToString());
            }
        }

        /// <summary>
        /// ログ書き込み
        /// </summary>
        /// <param name="fmt"></param>
        public static void LogWrite(string fmt)
        {
            try
            {
                if (fmt == null) { return; }

                if (mLog == null)
                {
                    Debug.Print(fmt);
                    return;
                }

                mLog.LogWrite(fmt);
            }
            catch (Exception e)
            {
                Debug.Print("LogWrite Exception\n{0}", e.ToString());
            }
        }

        #endregion
    }
}
