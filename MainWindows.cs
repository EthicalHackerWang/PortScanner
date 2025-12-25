using PortScanner.Core.Models;
using PortScanner.Core.Models.Events;
using PortScanner.Core.Services;
using PortScanner.Core.Services.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WindowsApp
{
    public partial class MainWindow : Form
    {
        // 后端服务
        private IPortScannerService _scannerService;
        private IConfigurationService _configService;
        private IResultExportService _exportService;

        // 扫描结果列表
        private List<ScanResult> _scanResults = new List<ScanResult>();
        private bool _isScanning = false;

        public MainWindow()
        {
            InitializeComponent();
            InitializeServices();

            // 设置默认值
            cmbProtocol.SelectedIndex = 0;
            lblOpenPorts.Text = "0";
            lblTotalPorts.Text = "0";
        }

        private void InitializeServices()
        {
            try
            {
                _configService = new ConfigurationService();

                // 加载配置
                var appConfig = _configService.LoadAppConfigAsync().Result;

                // 创建服务检测器
                var serviceDetector = new ServiceDetector(appConfig?.ServiceDatabase);

                // 创建扫描服务
                _scannerService = new PortScannerService(serviceDetector, _configService);

                // 创建导出服务
                _exportService = new ResultExportService();

                // 订阅事件
                _scannerService.ProgressChanged += ScannerService_ProgressChanged;
                _scannerService.ResultFound += ScannerService_ResultFound;
                _scannerService.StatusChanged += ScannerService_StatusChanged;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"初始化服务失败: {ex.Message}", "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async void BtnStart_Click(object sender, EventArgs e)
        {
            if (_isScanning)
            {
                MessageBox.Show("扫描正在进行中", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                // 验证输入
                if (!ValidateInputs())
                    return;

                // 创建扫描配置
                var config = new ScanConfig
                {
                    Target = txtTarget.Text.Trim(),
                    StartPort = int.Parse(txtStartPort.Text),
                    EndPort = int.Parse(txtEndPort.Text),
                    MaxThreads = int.Parse(txtThreads.Text),
                    Timeout = int.Parse(txtTimeout.Text),
                    Protocol = cmbProtocol.SelectedIndex == 0 ? ScanProtocol.TCP : ScanProtocol.UDP,
                    RandomizePorts = chkRandomize.Checked
                };

                // 验证配置
                if (!ValidateConfig(config))
                    return;

                // 更新UI状态
                _isScanning = true;
                btnStart.Enabled = false;
                btnStop.Enabled = true;
                btnExport.Enabled = false;
                lblStatus.Text = "状态: 正在初始化...";
                progressBar.Value = 0;
                lblProgress.Text = "0.0%";
                lblOpenPorts.Text = "0";
                lblTotalPorts.Text = "0";

                // 清空之前的扫描结果
                _scanResults.Clear();
                dataGridView.Rows.Clear();

                // 开始扫描
                lblStatus.Text = "状态: 正在扫描...";
                var report = await _scannerService.StartScanAsync(config);

                // 扫描完成
                lblStatus.Text = "状态: 扫描完成";
                lblProgress.Text = "100%";
                progressBar.Value = 100;
                _isScanning = false;
                btnStart.Enabled = true;
                btnStop.Enabled = false;
                btnExport.Enabled = _scanResults.Count > 0;

                // 显示完成消息
                MessageBox.Show($"扫描完成！\n\n" +
                              $"总端口数: {report.Statistics.TotalPorts}\n" +
                              $"开放端口: {report.Statistics.OpenPorts}\n" +
                              $"关闭端口: {report.Statistics.ClosedPorts}\n" +
                              $"成功率: {report.Statistics.SuccessRate:F2}%\n" +
                              $"总耗时: {report.Statistics.TotalTime?.TotalSeconds:F2}秒",
                              "扫描完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show($"配置错误: {ex.Message}", "配置错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                ResetUI();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"扫描失败: {ex.Message}", "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                ResetUI();
            }
        }

        private void BtnStop_Click(object sender, EventArgs e)
        {
            try
            {
                _scannerService.StopScan();
                lblStatus.Text = "状态: 正在停止...";
                btnStop.Enabled = false;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"停止扫描失败: {ex.Message}", "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async void BtnExport_Click(object sender, EventArgs e)
        {
            if (_scanResults.Count == 0)
            {
                MessageBox.Show("没有扫描结果可以导出", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                using (var dialog = new SaveFileDialog())
                {
                    dialog.Filter = "文本文件 (*.txt)|*.txt|CSV文件 (*.csv)|*.csv|JSON文件 (*.json)|*.json";
                    dialog.DefaultExt = ".txt";
                    dialog.FileName = $"端口扫描_{DateTime.Now:yyyyMMdd_HHmmss}";

                    if (dialog.ShowDialog() == DialogResult.OK)
                    {
                        // 创建扫描配置用于导出
                        var exportConfig = new ScanConfig
                        {
                            Target = txtTarget.Text,
                            StartPort = int.Parse(txtStartPort.Text),
                            EndPort = int.Parse(txtEndPort.Text),
                            Protocol = cmbProtocol.SelectedIndex == 0 ? ScanProtocol.TCP : ScanProtocol.UDP
                        };

                        // 根据文件扩展名选择导出格式
                        if (dialog.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                        {
                            await _exportService.ExportToCsvAsync(_scanResults, dialog.FileName, exportConfig);
                        }
                        else if (dialog.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                        {
                            await _exportService.ExportToJsonAsync(_scanResults, dialog.FileName, exportConfig);
                        }
                        else
                        {
                            await _exportService.ExportToTextAsync(_scanResults, dialog.FileName, exportConfig);
                        }

                        MessageBox.Show($"结果已成功导出到:\n{dialog.FileName}", "导出成功",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"导出失败: {ex.Message}", "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private bool ValidateInputs()
        {
            // 检查目标地址
            if (string.IsNullOrWhiteSpace(txtTarget.Text))
            {
                MessageBox.Show("目标地址不能为空", "验证错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtTarget.Focus();
                return false;
            }

            // 检查端口范围
            if (!int.TryParse(txtStartPort.Text, out int startPort) ||
                !int.TryParse(txtEndPort.Text, out int endPort))
            {
                MessageBox.Show("端口范围必须是有效的数字", "验证错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtStartPort.Focus();
                return false;
            }

            // 检查线程数
            if (!int.TryParse(txtThreads.Text, out int threads))
            {
                MessageBox.Show("线程数必须是有效的数字", "验证错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtThreads.Focus();
                return false;
            }

            // 检查超时时间
            if (!int.TryParse(txtTimeout.Text, out int timeout))
            {
                MessageBox.Show("超时时间必须是有效的数字", "验证错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtTimeout.Focus();
                return false;
            }

            return true;
        }

        private bool ValidateConfig(ScanConfig config)
        {
            // 检查端口范围
            if (config.StartPort < 1 || config.StartPort > 65535)
            {
                MessageBox.Show("起始端口必须在1-65535之间", "验证错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtStartPort.Focus();
                return false;
            }

            if (config.EndPort < 1 || config.EndPort > 65535)
            {
                MessageBox.Show("结束端口必须在1-65535之间", "验证错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtEndPort.Focus();
                return false;
            }

            if (config.StartPort > config.EndPort)
            {
                MessageBox.Show("起始端口不能大于结束端口", "验证错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtStartPort.Focus();
                return false;
            }

            // 检查线程数
            if (config.MaxThreads < 1 || config.MaxThreads > 1000)
            {
                MessageBox.Show("线程数必须在1-1000之间", "验证错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtThreads.Focus();
                return false;
            }

            // 检查超时时间
            if (config.Timeout < 100 || config.Timeout > 30000)
            {
                MessageBox.Show("超时时间必须在100-30000毫秒之间", "验证错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtTimeout.Focus();
                return false;
            }

            // 检查端口数量
            int portCount = config.EndPort - config.StartPort + 1;
            if (portCount > 100000)
            {
                var result = MessageBox.Show($"您将扫描 {portCount} 个端口，这可能需要较长时间。\n是否继续？",
                    "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

                return result == DialogResult.Yes;
            }

            return true;
        }

        private void ResetUI()
        {
            _isScanning = false;
            btnStart.Enabled = true;
            btnStop.Enabled = false;
            btnExport.Enabled = _scanResults.Count > 0;
            lblStatus.Text = "状态: 准备就绪";
        }

        // 事件处理程序
        private void ScannerService_ProgressChanged(object sender, ScanProgressEventArgs e)
        {
            // 使用Invoke确保在UI线程上更新
            if (InvokeRequired)
            {
                Invoke(new Action(() => ScannerService_ProgressChanged(sender, e)));
                return;
            }

            progressBar.Value = (int)e.ProcessPercentage;
            lblProgress.Text = $"{e.ProcessPercentage:F1}%";
            lblTotalPorts.Text = e.ScannedCount.ToString();
            lblOpenPorts.Text = e.OpenPortsCount.ToString();

            if (e.EstimatedRemainingTime.HasValue)
            {
                lblStatus.Text = $"状态: 扫描中... 剩余: {FormatTimeSpan(e.EstimatedRemainingTime.Value)}";
            }
            else
            {
                lblStatus.Text = "状态: 扫描中...";
            }
        }

        private void ScannerService_ResultFound(object sender, ScanResultEventArgs e)
        {
            if (InvokeRequired)
            {
                Invoke(new Action(() => ScannerService_ResultFound(sender, e)));
                return;
            }

            // 添加到结果列表
            _scanResults.Add(e.Result);

            // 添加到DataGridView
            dataGridView.Rows.Add(
                e.Result.Port,
                FormatStatus(e.Result.Status),
                e.Result.Protocol,
                e.Result.ServiceName ?? "未知",
                e.Result.ResponseTime,
                e.Result.ScanTime.ToString("HH:mm:ss")
            );
        }

        private void ScannerService_StatusChanged(object sender, ScanStatusEventArgs e)
        {
            if (InvokeRequired)
            {
                Invoke(new Action(() => ScannerService_StatusChanged(sender, e)));
                return;
            }

            switch (e.NewState)
            {
                case ScanState.Completed:
                    lblStatus.Text = "状态: 扫描完成";
                    toolStripStatusLabel1.Text = "端口扫描器 v1.0 - 扫描完成";
                    ResetUI();
                    break;

                case ScanState.Error:
                    lblStatus.Text = $"状态: 错误 - {e.Reason}";
                    toolStripStatusLabel1.Text = $"端口扫描器 v1.0 - 错误: {e.Reason}";
                    ResetUI();
                    break;

                case ScanState.Stopped:
                    lblStatus.Text = "状态: 扫描已停止";
                    toolStripStatusLabel1.Text = "端口扫描器 v1.0 - 扫描已停止";
                    ResetUI();
                    break;

                case ScanState.Paused:
                    lblStatus.Text = "状态: 扫描已暂停";
                    toolStripStatusLabel1.Text = "端口扫描器 v1.0 - 扫描已暂停";
                    break;

                case ScanState.Running:
                    lblStatus.Text = "状态: 扫描中...";
                    toolStripStatusLabel1.Text = "端口扫描器 v1.0 - 扫描中";
                    break;
            }
        }

        private string FormatStatus(PortStatus status)
        {
            return status switch
            {
                PortStatus.Open => "开放",
                PortStatus.Closed => "关闭",
                PortStatus.Filtered => "过滤",
                PortStatus.Error => "错误",
                _ => "未知"
            };
        }

        private string FormatTimeSpan(TimeSpan timeSpan)
        {
            if (timeSpan.TotalHours >= 1)
                return $"{timeSpan.Hours}小时 {timeSpan.Minutes}分钟";
            else if (timeSpan.TotalMinutes >= 1)
                return $"{timeSpan.Minutes}分钟 {timeSpan.Seconds}秒";
            else
                return $"{timeSpan.Seconds}秒";
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);

            try
            {
                // 停止扫描
                _scannerService?.StopScan();

                // 释放资源
                if (_scannerService is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }
            catch
            {
                // 忽略关闭时的错误
            }
        }
    }
}