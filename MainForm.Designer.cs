namespace NetworkConditionSimulator
{
    partial class MainForm
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            this.tabControl = new System.Windows.Forms.TabControl();
            this.tabMain = new System.Windows.Forms.TabPage();
            this.splitContainerMain = new System.Windows.Forms.SplitContainer();
            this.grpAdapter = new System.Windows.Forms.GroupBox();
            this.btnDetectPorts = new System.Windows.Forms.Button();
            this.cboAdapter = new System.Windows.Forms.ComboBox();
            this.lblAdapter = new System.Windows.Forms.Label();
            this.txtAdapterInfo = new System.Windows.Forms.TextBox();
            this.grpConditions = new System.Windows.Forms.GroupBox();
            this.numCorruption = new System.Windows.Forms.NumericUpDown();
            this.lblCorruption = new System.Windows.Forms.Label();
            this.chkInterruptConnection = new System.Windows.Forms.CheckBox();
            this.numInterruptDuration = new System.Windows.Forms.NumericUpDown();
            this.lblInterruptDuration = new System.Windows.Forms.Label();
            this.numInterruptInterval = new System.Windows.Forms.NumericUpDown();
            this.lblInterruptInterval = new System.Windows.Forms.Label();
            this.numPacketLoss = new System.Windows.Forms.NumericUpDown();
            this.lblPacketLoss = new System.Windows.Forms.Label();
            this.numJitter = new System.Windows.Forms.NumericUpDown();
            this.lblJitter = new System.Windows.Forms.Label();
            this.numLatency = new System.Windows.Forms.NumericUpDown();
            this.lblLatency = new System.Windows.Forms.Label();
            this.grpWinDivertOptions = new System.Windows.Forms.GroupBox();
            this.chkUseWinDivert = new System.Windows.Forms.CheckBox();
            this.txtFilter = new System.Windows.Forms.TextBox();
            this.lblFilter = new System.Windows.Forms.Label();
            this.grpLocalSimulation = new System.Windows.Forms.GroupBox();
            this.lblLocalSimInfo = new System.Windows.Forms.Label();
            this.lblLocalSimPort = new System.Windows.Forms.Label();
            this.numLocalSimPort = new System.Windows.Forms.NumericUpDown();
            this.chkRejectExternal = new System.Windows.Forms.CheckBox();
            this.grpFirewallOptions = new System.Windows.Forms.GroupBox();
            this.lblFirewallInfo = new System.Windows.Forms.Label();
            this.grpControls = new System.Windows.Forms.GroupBox();
            this.btnExportDiagnostics = new System.Windows.Forms.Button();
            this.btnEmergencyRestore = new System.Windows.Forms.Button();
            this.btnStop = new System.Windows.Forms.Button();
            this.btnStart = new System.Windows.Forms.Button();
            this.lblSimulationStatus = new System.Windows.Forms.Label();
            this.lblStatusLabel = new System.Windows.Forms.Label();
            this.lblBackendStatus = new System.Windows.Forms.Label();
            this.lblAdminStatus = new System.Windows.Forms.Label();
            this.lblDriverStatus = new System.Windows.Forms.Label();
            this.grpMonitoring = new System.Windows.Forms.GroupBox();
            this.lblQueueSize = new System.Windows.Forms.Label();
            this.lblBytesProcessed = new System.Windows.Forms.Label();
            this.lblPacketsCorrupted = new System.Windows.Forms.Label();
            this.lblPacketsDropped = new System.Windows.Forms.Label();
            this.lblPacketsDelayed = new System.Windows.Forms.Label();
            this.lblPacketsProcessed = new System.Windows.Forms.Label();
            this.lblDownloadRate = new System.Windows.Forms.Label();
            this.lblUploadRate = new System.Windows.Forms.Label();
            this.lblConnectionStatus = new System.Windows.Forms.Label();
            this.grpResourceUsage = new System.Windows.Forms.GroupBox();
            this.lblMemoryUsage = new System.Windows.Forms.Label();
            this.lblThreadCount = new System.Windows.Forms.Label();
            this.lblHandleCount = new System.Windows.Forms.Label();
            this.tabLog = new System.Windows.Forms.TabPage();
            this.txtLog = new System.Windows.Forms.RichTextBox();
            this.tabInfo = new System.Windows.Forms.TabPage();
            this.txtInfo = new System.Windows.Forms.TextBox();
            this.toolTip = new System.Windows.Forms.ToolTip(this.components);
            this.cboBackend = new System.Windows.Forms.ComboBox();
            this.lblBackend = new System.Windows.Forms.Label();
            this.tabControl.SuspendLayout();
            this.tabMain.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.splitContainerMain)).BeginInit();
            this.splitContainerMain.Panel1.SuspendLayout();
            this.splitContainerMain.Panel2.SuspendLayout();
            this.splitContainerMain.SuspendLayout();
            this.grpAdapter.SuspendLayout();
            this.grpConditions.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numCorruption)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numInterruptDuration)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numInterruptInterval)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numPacketLoss)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numJitter)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numLatency)).BeginInit();
            this.grpWinDivertOptions.SuspendLayout();
            this.grpLocalSimulation.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numLocalSimPort)).BeginInit();
            this.grpFirewallOptions.SuspendLayout();
            this.grpControls.SuspendLayout();
            this.grpMonitoring.SuspendLayout();
            this.grpResourceUsage.SuspendLayout();
            this.tabLog.SuspendLayout();
            this.tabInfo.SuspendLayout();
            this.SuspendLayout();
            //
            // tabControl
            //
            this.tabControl.Controls.Add(this.tabMain);
            this.tabControl.Controls.Add(this.tabLog);
            this.tabControl.Controls.Add(this.tabInfo);
            this.tabControl.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tabControl.Location = new System.Drawing.Point(0, 0);
            this.tabControl.Name = "tabControl";
            this.tabControl.SelectedIndex = 0;
            this.tabControl.Size = new System.Drawing.Size(980, 730);
            this.tabControl.TabIndex = 0;
            //
            // tabMain
            //
            this.tabMain.Controls.Add(this.splitContainerMain);
            this.tabMain.Location = new System.Drawing.Point(4, 24);
            this.tabMain.Name = "tabMain";
            this.tabMain.Padding = new System.Windows.Forms.Padding(3);
            this.tabMain.Size = new System.Drawing.Size(972, 702);
            this.tabMain.TabIndex = 0;
            this.tabMain.Text = "Main";
            this.tabMain.UseVisualStyleBackColor = true;
            //
            // splitContainerMain
            //
            this.splitContainerMain.Dock = System.Windows.Forms.DockStyle.Fill;
            this.splitContainerMain.FixedPanel = System.Windows.Forms.FixedPanel.Panel1;
            this.splitContainerMain.Location = new System.Drawing.Point(3, 3);
            this.splitContainerMain.Name = "splitContainerMain";
            this.splitContainerMain.Orientation = System.Windows.Forms.Orientation.Horizontal;
            //
            // splitContainerMain.Panel1
            //
            this.splitContainerMain.Panel1.Controls.Add(this.grpResourceUsage);
            this.splitContainerMain.Panel1.Controls.Add(this.grpMonitoring);
            this.splitContainerMain.Panel1.Controls.Add(this.grpControls);
            this.splitContainerMain.Panel1.Controls.Add(this.grpFirewallOptions);
            this.splitContainerMain.Panel1.Controls.Add(this.grpLocalSimulation);
            this.splitContainerMain.Panel1.Controls.Add(this.grpWinDivertOptions);
            this.splitContainerMain.Panel1.Controls.Add(this.grpConditions);
            this.splitContainerMain.Panel1.Controls.Add(this.grpAdapter);
            this.splitContainerMain.Panel1.Controls.Add(this.cboBackend);
            this.splitContainerMain.Panel1.Controls.Add(this.lblBackend);
            //
            // splitContainerMain.Panel2
            //
            this.splitContainerMain.Panel2.Controls.Add(this.txtLog);
            this.splitContainerMain.Size = new System.Drawing.Size(966, 696);
            this.splitContainerMain.SplitterDistance = 520;
            this.splitContainerMain.TabIndex = 0;
            //
            // grpAdapter
            //
            this.grpAdapter.Controls.Add(this.btnDetectPorts);
            this.grpAdapter.Controls.Add(this.cboAdapter);
            this.grpAdapter.Controls.Add(this.lblAdapter);
            this.grpAdapter.Controls.Add(this.txtAdapterInfo);
            this.grpAdapter.Location = new System.Drawing.Point(6, 30);
            this.grpAdapter.Name = "grpAdapter";
            this.grpAdapter.Size = new System.Drawing.Size(420, 185);
            this.grpAdapter.TabIndex = 0;
            this.grpAdapter.TabStop = false;
            this.grpAdapter.Text = "Network Adapter";
            //
            // btnDetectPorts
            //
            this.btnDetectPorts.Location = new System.Drawing.Point(330, 22);
            this.btnDetectPorts.Name = "btnDetectPorts";
            this.btnDetectPorts.Size = new System.Drawing.Size(80, 23);
            this.btnDetectPorts.TabIndex = 3;
            this.btnDetectPorts.Text = "Detect Ports";
            this.btnDetectPorts.UseVisualStyleBackColor = true;
            this.btnDetectPorts.Click += new System.EventHandler(this.btnDetectPorts_Click);
            //
            // cboAdapter
            //
            this.cboAdapter.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.cboAdapter.FormattingEnabled = true;
            this.cboAdapter.Location = new System.Drawing.Point(90, 22);
            this.cboAdapter.Name = "cboAdapter";
            this.cboAdapter.Size = new System.Drawing.Size(230, 23);
            this.cboAdapter.TabIndex = 1;
            this.cboAdapter.SelectedIndexChanged += new System.EventHandler(this.cboAdapter_SelectedIndexChanged);
            //
            // lblAdapter
            //
            this.lblAdapter.AutoSize = true;
            this.lblAdapter.Location = new System.Drawing.Point(6, 25);
            this.lblAdapter.Name = "lblAdapter";
            this.lblAdapter.Size = new System.Drawing.Size(54, 15);
            this.lblAdapter.TabIndex = 0;
            this.lblAdapter.Text = "Adapter:";
            //
            // txtAdapterInfo
            //
            this.txtAdapterInfo.BackColor = System.Drawing.SystemColors.ControlLight;
            this.txtAdapterInfo.Location = new System.Drawing.Point(6, 51);
            this.txtAdapterInfo.Multiline = true;
            this.txtAdapterInfo.Name = "txtAdapterInfo";
            this.txtAdapterInfo.ReadOnly = true;
            this.txtAdapterInfo.ScrollBars = System.Windows.Forms.ScrollBars.Vertical;
            this.txtAdapterInfo.Size = new System.Drawing.Size(404, 125);
            this.txtAdapterInfo.TabIndex = 2;
            //
            // grpConditions
            //
            this.grpConditions.Controls.Add(this.numCorruption);
            this.grpConditions.Controls.Add(this.lblCorruption);
            this.grpConditions.Controls.Add(this.chkInterruptConnection);
            this.grpConditions.Controls.Add(this.numInterruptDuration);
            this.grpConditions.Controls.Add(this.lblInterruptDuration);
            this.grpConditions.Controls.Add(this.numInterruptInterval);
            this.grpConditions.Controls.Add(this.lblInterruptInterval);
            this.grpConditions.Controls.Add(this.numPacketLoss);
            this.grpConditions.Controls.Add(this.lblPacketLoss);
            this.grpConditions.Controls.Add(this.numJitter);
            this.grpConditions.Controls.Add(this.lblJitter);
            this.grpConditions.Controls.Add(this.numLatency);
            this.grpConditions.Controls.Add(this.lblLatency);
            this.grpConditions.Location = new System.Drawing.Point(432, 30);
            this.grpConditions.Name = "grpConditions";
            this.grpConditions.Size = new System.Drawing.Size(520, 160);
            this.grpConditions.TabIndex = 1;
            this.grpConditions.TabStop = false;
            this.grpConditions.Text = "Network Conditions";
            //
            // numCorruption
            //
            this.numCorruption.DecimalPlaces = 1;
            this.numCorruption.Increment = new decimal(new int[] { 1, 0, 0, 65536 });
            this.numCorruption.Location = new System.Drawing.Point(370, 25);
            this.numCorruption.Maximum = new decimal(new int[] { 100, 0, 0, 0 });
            this.numCorruption.Name = "numCorruption";
            this.numCorruption.Size = new System.Drawing.Size(100, 23);
            this.numCorruption.TabIndex = 12;
            this.toolTip.SetToolTip(this.numCorruption, "Packet corruption percentage (bit-flip errors). WinDivert backend only.");
            //
            // lblCorruption
            //
            this.lblCorruption.AutoSize = true;
            this.lblCorruption.Location = new System.Drawing.Point(280, 27);
            this.lblCorruption.Name = "lblCorruption";
            this.lblCorruption.Size = new System.Drawing.Size(90, 15);
            this.lblCorruption.TabIndex = 11;
            this.lblCorruption.Text = "Corruption %:";
            //
            // chkInterruptConnection
            //
            this.chkInterruptConnection.AutoSize = true;
            this.chkInterruptConnection.Location = new System.Drawing.Point(9, 130);
            this.chkInterruptConnection.Name = "chkInterruptConnection";
            this.chkInterruptConnection.Size = new System.Drawing.Size(180, 19);
            this.chkInterruptConnection.TabIndex = 10;
            this.chkInterruptConnection.Text = "Enable Connection Interrupt";
            this.chkInterruptConnection.UseVisualStyleBackColor = true;
            this.chkInterruptConnection.CheckedChanged += new System.EventHandler(this.chkInterruptConnection_CheckedChanged);
            //
            // numInterruptDuration
            //
            this.numInterruptDuration.Enabled = false;
            this.numInterruptDuration.Increment = new decimal(new int[] { 100, 0, 0, 0 });
            this.numInterruptDuration.Location = new System.Drawing.Point(370, 95);
            this.numInterruptDuration.Maximum = new decimal(new int[] { 300000, 0, 0, 0 });
            this.numInterruptDuration.Minimum = new decimal(new int[] { 100, 0, 0, 0 });
            this.numInterruptDuration.Name = "numInterruptDuration";
            this.numInterruptDuration.Size = new System.Drawing.Size(100, 23);
            this.numInterruptDuration.TabIndex = 9;
            this.numInterruptDuration.Value = new decimal(new int[] { 500, 0, 0, 0 });
            //
            // lblInterruptDuration
            //
            this.lblInterruptDuration.AutoSize = true;
            this.lblInterruptDuration.Location = new System.Drawing.Point(280, 97);
            this.lblInterruptDuration.Name = "lblInterruptDuration";
            this.lblInterruptDuration.Size = new System.Drawing.Size(94, 15);
            this.lblInterruptDuration.TabIndex = 8;
            this.lblInterruptDuration.Text = "Duration (ms):";
            //
            // numInterruptInterval
            //
            this.numInterruptInterval.Enabled = false;
            this.numInterruptInterval.Increment = new decimal(new int[] { 1000, 0, 0, 0 });
            this.numInterruptInterval.Location = new System.Drawing.Point(120, 95);
            this.numInterruptInterval.Maximum = new decimal(new int[] { 300000, 0, 0, 0 });
            this.numInterruptInterval.Minimum = new decimal(new int[] { 1000, 0, 0, 0 });
            this.numInterruptInterval.Name = "numInterruptInterval";
            this.numInterruptInterval.Size = new System.Drawing.Size(100, 23);
            this.numInterruptInterval.TabIndex = 7;
            this.numInterruptInterval.Value = new decimal(new int[] { 5000, 0, 0, 0 });
            //
            // lblInterruptInterval
            //
            this.lblInterruptInterval.AutoSize = true;
            this.lblInterruptInterval.Location = new System.Drawing.Point(6, 97);
            this.lblInterruptInterval.Name = "lblInterruptInterval";
            this.lblInterruptInterval.Size = new System.Drawing.Size(90, 15);
            this.lblInterruptInterval.TabIndex = 6;
            this.lblInterruptInterval.Text = "Interval (ms):";
            //
            // numPacketLoss
            //
            this.numPacketLoss.DecimalPlaces = 1;
            this.numPacketLoss.Increment = new decimal(new int[] { 1, 0, 0, 65536 });
            this.numPacketLoss.Location = new System.Drawing.Point(120, 60);
            this.numPacketLoss.Maximum = new decimal(new int[] { 100, 0, 0, 0 });
            this.numPacketLoss.Name = "numPacketLoss";
            this.numPacketLoss.Size = new System.Drawing.Size(100, 23);
            this.numPacketLoss.TabIndex = 5;
            this.toolTip.SetToolTip(this.numPacketLoss, "Packet loss percentage (0-100%). WinDivert backend only.");
            //
            // lblPacketLoss
            //
            this.lblPacketLoss.AutoSize = true;
            this.lblPacketLoss.Location = new System.Drawing.Point(6, 62);
            this.lblPacketLoss.Name = "lblPacketLoss";
            this.lblPacketLoss.Size = new System.Drawing.Size(95, 15);
            this.lblPacketLoss.TabIndex = 4;
            this.lblPacketLoss.Text = "Packet Loss %:";
            //
            // numJitter
            //
            this.numJitter.Increment = new decimal(new int[] { 10, 0, 0, 0 });
            this.numJitter.Location = new System.Drawing.Point(370, 60);
            this.numJitter.Maximum = new decimal(new int[] { 5000, 0, 0, 0 });
            this.numJitter.Name = "numJitter";
            this.numJitter.Size = new System.Drawing.Size(100, 23);
            this.numJitter.TabIndex = 3;
            this.toolTip.SetToolTip(this.numJitter, "Jitter variance (±ms). Added to base latency. WinDivert backend only.");
            //
            // lblJitter
            //
            this.lblJitter.AutoSize = true;
            this.lblJitter.Location = new System.Drawing.Point(280, 62);
            this.lblJitter.Name = "lblJitter";
            this.lblJitter.Size = new System.Drawing.Size(75, 15);
            this.lblJitter.TabIndex = 2;
            this.lblJitter.Text = "Jitter (±ms):";
            //
            // numLatency
            //
            this.numLatency.Increment = new decimal(new int[] { 10, 0, 0, 0 });
            this.numLatency.Location = new System.Drawing.Point(120, 25);
            this.numLatency.Maximum = new decimal(new int[] { 5000, 0, 0, 0 });
            this.numLatency.Name = "numLatency";
            this.numLatency.Size = new System.Drawing.Size(100, 23);
            this.numLatency.TabIndex = 1;
            this.toolTip.SetToolTip(this.numLatency, "Base latency in milliseconds (0-5000). WinDivert backend only.");
            //
            // lblLatency
            //
            this.lblLatency.AutoSize = true;
            this.lblLatency.Location = new System.Drawing.Point(6, 27);
            this.lblLatency.Name = "lblLatency";
            this.lblLatency.Size = new System.Drawing.Size(85, 15);
            this.lblLatency.TabIndex = 0;
            this.lblLatency.Text = "Latency (ms):";
            //
            // grpWinDivertOptions
            //
            this.grpWinDivertOptions.Controls.Add(this.chkUseWinDivert);
            this.grpWinDivertOptions.Controls.Add(this.txtFilter);
            this.grpWinDivertOptions.Controls.Add(this.lblFilter);
            this.grpWinDivertOptions.Location = new System.Drawing.Point(432, 196);
            this.grpWinDivertOptions.Name = "grpWinDivertOptions";
            this.grpWinDivertOptions.Size = new System.Drawing.Size(520, 80);
            this.grpWinDivertOptions.TabIndex = 4;
            this.grpWinDivertOptions.TabStop = false;
            this.grpWinDivertOptions.Text = "WinDivert Options (Full Features - Requires Admin + Driver)";
            this.grpWinDivertOptions.Visible = false;
            //
            // chkUseWinDivert
            //
            this.chkUseWinDivert.AutoSize = true;
            this.chkUseWinDivert.Location = new System.Drawing.Point(9, 25);
            this.chkUseWinDivert.Name = "chkUseWinDivert";
            this.chkUseWinDivert.Size = new System.Drawing.Size(160, 19);
            this.chkUseWinDivert.TabIndex = 2;
            this.chkUseWinDivert.Text = "Use WinDivert (legacy)";
            this.chkUseWinDivert.UseVisualStyleBackColor = true;
            this.chkUseWinDivert.CheckedChanged += new System.EventHandler(this.chkUseWinDivert_CheckedChanged);
            //
            // txtFilter
            //
            this.txtFilter.Location = new System.Drawing.Point(90, 48);
            this.txtFilter.Name = "txtFilter";
            this.txtFilter.Size = new System.Drawing.Size(420, 23);
            this.txtFilter.TabIndex = 1;
            this.txtFilter.Text = "(outbound || inbound) && (tcp.Port >= 7000 && tcp.Port <= 8000 || udp.Port >= 52000 && udp.Port <= 55000 || udp.Port >= 54292 && udp.Port <= 54320)";
            this.txtFilter.TextChanged += new System.EventHandler(this.txtFilter_TextChanged);
            //
            // lblFilter
            //
            this.lblFilter.AutoSize = true;
            this.lblFilter.Location = new System.Drawing.Point(6, 51);
            this.lblFilter.Name = "lblFilter";
            this.lblFilter.Size = new System.Drawing.Size(80, 15);
            this.lblFilter.TabIndex = 0;
            this.lblFilter.Text = "Packet Filter:";
            //
            // grpLocalSimulation
            //
            this.grpLocalSimulation.Controls.Add(this.lblLocalSimInfo);
            this.grpLocalSimulation.Controls.Add(this.lblLocalSimPort);
            this.grpLocalSimulation.Controls.Add(this.numLocalSimPort);
            this.grpLocalSimulation.Controls.Add(this.chkRejectExternal);
            this.grpLocalSimulation.Location = new System.Drawing.Point(432, 196);
            this.grpLocalSimulation.Name = "grpLocalSimulation";
            this.grpLocalSimulation.Size = new System.Drawing.Size(520, 80);
            this.grpLocalSimulation.TabIndex = 5;
            this.grpLocalSimulation.TabStop = false;
            this.grpLocalSimulation.Text = "Local Simulation (Safe Mode - No Admin, No Driver, No Firewall)";
            this.grpLocalSimulation.Visible = true;
            //
            // lblLocalSimInfo
            //
            this.lblLocalSimInfo.AutoSize = true;
            this.lblLocalSimInfo.ForeColor = System.Drawing.Color.Green;
            this.lblLocalSimInfo.Location = new System.Drawing.Point(6, 25);
            this.lblLocalSimInfo.Name = "lblLocalSimInfo";
            this.lblLocalSimInfo.Size = new System.Drawing.Size(450, 15);
            this.lblLocalSimInfo.TabIndex = 3;
            this.lblLocalSimInfo.Text = "✓ Isolated localhost mock environment  ✓ No system changes  ✓ Safe for testing";
            //
            // lblLocalSimPort
            //
            this.lblLocalSimPort.AutoSize = true;
            this.lblLocalSimPort.Location = new System.Drawing.Point(6, 50);
            this.lblLocalSimPort.Name = "lblLocalSimPort";
            this.lblLocalSimPort.Size = new System.Drawing.Size(95, 15);
            this.lblLocalSimPort.TabIndex = 2;
            this.lblLocalSimPort.Text = "Server Port:";
            //
            // numLocalSimPort
            //
            this.numLocalSimPort.Location = new System.Drawing.Point(110, 48);
            this.numLocalSimPort.Maximum = new decimal(new int[] { 65535, 0, 0, 0 });
            this.numLocalSimPort.Minimum = new decimal(new int[] { 1024, 0, 0, 0 });
            this.numLocalSimPort.Name = "numLocalSimPort";
            this.numLocalSimPort.Size = new System.Drawing.Size(80, 23);
            this.numLocalSimPort.TabIndex = 1;
            this.numLocalSimPort.Value = new decimal(new int[] { 7777, 0, 0, 0 });
            //
            // chkRejectExternal
            //
            this.chkRejectExternal.AutoSize = true;
            this.chkRejectExternal.Checked = true;
            this.chkRejectExternal.CheckState = System.Windows.Forms.CheckState.Checked;
            this.chkRejectExternal.Location = new System.Drawing.Point(220, 48);
            this.chkRejectExternal.Name = "chkRejectExternal";
            this.chkRejectExternal.Size = new System.Drawing.Size(180, 19);
            this.chkRejectExternal.TabIndex = 0;
            this.chkRejectExternal.Text = "Reject External Destinations";
            this.chkRejectExternal.UseVisualStyleBackColor = true;
            //
            // grpFirewallOptions
            //
            this.grpFirewallOptions.Controls.Add(this.lblFirewallInfo);
            this.grpFirewallOptions.Location = new System.Drawing.Point(432, 196);
            this.grpFirewallOptions.Name = "grpFirewallOptions";
            this.grpFirewallOptions.Size = new System.Drawing.Size(520, 80);
            this.grpFirewallOptions.TabIndex = 6;
            this.grpFirewallOptions.TabStop = false;
            this.grpFirewallOptions.Text = "Windows Firewall (Interrupt Only - Requires Admin)";
            this.grpFirewallOptions.Visible = false;
            //
            // lblFirewallInfo
            //
            this.lblFirewallInfo.AutoSize = true;
            this.lblFirewallInfo.ForeColor = System.Drawing.Color.Orange;
            this.lblFirewallInfo.Location = new System.Drawing.Point(6, 25);
            this.lblFirewallInfo.Name = "lblFirewallInfo";
            this.lblFirewallInfo.Size = new System.Drawing.Size(450, 30);
            this.lblFirewallInfo.TabIndex = 0;
            this.lblFirewallInfo.Text = "⚠ Connection interruption only. No latency, jitter, loss, or corruption.\r\nRequires Administrator privileges.";
            //
            // grpControls
            //
            this.grpControls.Controls.Add(this.btnExportDiagnostics);
            this.grpControls.Controls.Add(this.btnEmergencyRestore);
            this.grpControls.Controls.Add(this.btnStop);
            this.grpControls.Controls.Add(this.btnStart);
            this.grpControls.Controls.Add(this.lblSimulationStatus);
            this.grpControls.Controls.Add(this.lblStatusLabel);
            this.grpControls.Controls.Add(this.lblBackendStatus);
            this.grpControls.Controls.Add(this.lblAdminStatus);
            this.grpControls.Controls.Add(this.lblDriverStatus);
            this.grpControls.Location = new System.Drawing.Point(6, 282);
            this.grpControls.Name = "grpControls";
            this.grpControls.Size = new System.Drawing.Size(946, 100);
            this.grpControls.TabIndex = 2;
            this.grpControls.TabStop = false;
            this.grpControls.Text = "Simulation Control";
            //
            // btnExportDiagnostics
            //
            this.btnExportDiagnostics.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(192)))), ((int)(((byte)(192)))), ((int)(((byte)(255)))));
            this.btnExportDiagnostics.Location = new System.Drawing.Point(750, 55);
            this.btnExportDiagnostics.Name = "btnExportDiagnostics";
            this.btnExportDiagnostics.Size = new System.Drawing.Size(150, 35);
            this.btnExportDiagnostics.TabIndex = 8;
            this.btnExportDiagnostics.Text = "Export Diagnostics";
            this.btnExportDiagnostics.UseVisualStyleBackColor = false;
            this.btnExportDiagnostics.Click += new System.EventHandler(this.btnExportDiagnostics_Click);
            //
            // btnEmergencyRestore
            //
            this.btnEmergencyRestore.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(255)))), ((int)(((byte)(192)))), ((int)(((byte)(192)))));
            this.btnEmergencyRestore.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            this.btnEmergencyRestore.Location = new System.Drawing.Point(750, 22);
            this.btnEmergencyRestore.Name = "btnEmergencyRestore";
            this.btnEmergencyRestore.Size = new System.Drawing.Size(150, 35);
            this.btnEmergencyRestore.TabIndex = 4;
            this.btnEmergencyRestore.Text = "EMERGENCY RESTORE";
            this.btnEmergencyRestore.UseVisualStyleBackColor = false;
            this.btnEmergencyRestore.Click += new System.EventHandler(this.btnEmergencyRestore_Click);
            //
            // btnStop
            //
            this.btnStop.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(255)))), ((int)(((byte)(224)))), ((int)(((byte)(192)))));
            this.btnStop.Enabled = false;
            this.btnStop.Font = new System.Drawing.Font("Segoe UI", 10F, System.Drawing.FontStyle.Bold);
            this.btnStop.Location = new System.Drawing.Point(170, 22);
            this.btnStop.Name = "btnStop";
            this.btnStop.Size = new System.Drawing.Size(140, 55);
            this.btnStop.TabIndex = 3;
            this.btnStop.Text = "STOP";
            this.btnStop.UseVisualStyleBackColor = false;
            this.btnStop.Click += new System.EventHandler(this.btnStop_Click);
            //
            // btnStart
            //
            this.btnStart.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(192)))), ((int)(((byte)(255)))), ((int)(((byte)(192)))));
            this.btnStart.Font = new System.Drawing.Font("Segoe UI", 10F, System.Drawing.FontStyle.Bold);
            this.btnStart.Location = new System.Drawing.Point(10, 22);
            this.btnStart.Name = "btnStart";
            this.btnStart.Size = new System.Drawing.Size(140, 55);
            this.btnStart.TabIndex = 2;
            this.btnStart.Text = "START";
            this.btnStart.UseVisualStyleBackColor = false;
            this.btnStart.Click += new System.EventHandler(this.btnStart_Click);
            //
            // lblSimulationStatus
            //
            this.lblSimulationStatus.AutoSize = true;
            this.lblSimulationStatus.Font = new System.Drawing.Font("Segoe UI", 12F, System.Drawing.FontStyle.Bold);
            this.lblSimulationStatus.ForeColor = System.Drawing.Color.Gray;
            this.lblSimulationStatus.Location = new System.Drawing.Point(340, 38);
            this.lblSimulationStatus.Name = "lblSimulationStatus";
            this.lblSimulationStatus.Size = new System.Drawing.Size(46, 21);
            this.lblSimulationStatus.TabIndex = 1;
            this.lblSimulationStatus.Text = "IDLE";
            //
            // lblStatusLabel
            //
            this.lblStatusLabel.AutoSize = true;
            this.lblStatusLabel.Location = new System.Drawing.Point(340, 22);
            this.lblStatusLabel.Name = "lblStatusLabel";
            this.lblStatusLabel.Size = new System.Drawing.Size(100, 15);
            this.lblStatusLabel.TabIndex = 0;
            this.lblStatusLabel.Text = "Simulation Status";
            //
            // lblBackendStatus
            //
            this.lblBackendStatus.AutoSize = true;
            this.lblBackendStatus.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            this.lblBackendStatus.Location = new System.Drawing.Point(340, 62);
            this.lblBackendStatus.Name = "lblBackendStatus";
            this.lblBackendStatus.Size = new System.Drawing.Size(100, 15);
            this.lblBackendStatus.TabIndex = 5;
            this.lblBackendStatus.Text = "Backend: Local";
            //
            // lblAdminStatus
            //
            this.lblAdminStatus.AutoSize = true;
            this.lblAdminStatus.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.lblAdminStatus.Location = new System.Drawing.Point(460, 62);
            this.lblAdminStatus.Name = "lblAdminStatus";
            this.lblAdminStatus.Size = new System.Drawing.Size(80, 15);
            this.lblAdminStatus.TabIndex = 6;
            this.lblAdminStatus.Text = "Admin: NO";
            //
            // lblDriverStatus
            //
            this.lblDriverStatus.AutoSize = true;
            this.lblDriverStatus.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.lblDriverStatus.Location = new System.Drawing.Point(560, 62);
            this.lblDriverStatus.Name = "lblDriverStatus";
            this.lblDriverStatus.Size = new System.Drawing.Size(80, 15);
            this.lblDriverStatus.TabIndex = 7;
            this.lblDriverStatus.Text = "Driver: N/A";
            //
            // grpMonitoring
            //
            this.grpMonitoring.Controls.Add(this.lblQueueSize);
            this.grpMonitoring.Controls.Add(this.lblBytesProcessed);
            this.grpMonitoring.Controls.Add(this.lblPacketsCorrupted);
            this.grpMonitoring.Controls.Add(this.lblPacketsDropped);
            this.grpMonitoring.Controls.Add(this.lblPacketsDelayed);
            this.grpMonitoring.Controls.Add(this.lblPacketsProcessed);
            this.grpMonitoring.Controls.Add(this.lblDownloadRate);
            this.grpMonitoring.Controls.Add(this.lblUploadRate);
            this.grpMonitoring.Controls.Add(this.lblConnectionStatus);
            this.grpMonitoring.Location = new System.Drawing.Point(6, 388);
            this.grpMonitoring.Name = "grpMonitoring";
            this.grpMonitoring.Size = new System.Drawing.Size(946, 130);
            this.grpMonitoring.TabIndex = 3;
            this.grpMonitoring.TabStop = false;
            this.grpMonitoring.Text = "Live Monitoring";
            //
            // lblQueueSize
            //
            this.lblQueueSize.AutoSize = true;
            this.lblQueueSize.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.lblQueueSize.Location = new System.Drawing.Point(500, 75);
            this.lblQueueSize.Name = "lblQueueSize";
            this.lblQueueSize.Size = new System.Drawing.Size(70, 15);
            this.lblQueueSize.TabIndex = 8;
            this.lblQueueSize.Text = "Queue: 0";
            //
            // lblBytesProcessed
            //
            this.lblBytesProcessed.AutoSize = true;
            this.lblBytesProcessed.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.lblBytesProcessed.Location = new System.Drawing.Point(500, 50);
            this.lblBytesProcessed.Name = "lblBytesProcessed";
            this.lblBytesProcessed.Size = new System.Drawing.Size(100, 15);
            this.lblBytesProcessed.TabIndex = 7;
            this.lblBytesProcessed.Text = "Data: 0.00 MB";
            //
            // lblPacketsCorrupted
            //
            this.lblPacketsCorrupted.AutoSize = true;
            this.lblPacketsCorrupted.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.lblPacketsCorrupted.Location = new System.Drawing.Point(500, 25);
            this.lblPacketsCorrupted.Name = "lblPacketsCorrupted";
            this.lblPacketsCorrupted.Size = new System.Drawing.Size(90, 15);
            this.lblPacketsCorrupted.TabIndex = 6;
            this.lblPacketsCorrupted.Text = "Corrupted: 0";
            //
            // lblPacketsDropped
            //
            this.lblPacketsDropped.AutoSize = true;
            this.lblPacketsDropped.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.lblPacketsDropped.Location = new System.Drawing.Point(300, 75);
            this.lblPacketsDropped.Name = "lblPacketsDropped";
            this.lblPacketsDropped.Size = new System.Drawing.Size(80, 15);
            this.lblPacketsDropped.TabIndex = 5;
            this.lblPacketsDropped.Text = "Dropped: 0";
            //
            // lblPacketsDelayed
            //
            this.lblPacketsDelayed.AutoSize = true;
            this.lblPacketsDelayed.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.lblPacketsDelayed.Location = new System.Drawing.Point(300, 50);
            this.lblPacketsDelayed.Name = "lblPacketsDelayed";
            this.lblPacketsDelayed.Size = new System.Drawing.Size(75, 15);
            this.lblPacketsDelayed.TabIndex = 4;
            this.lblPacketsDelayed.Text = "Delayed: 0";
            //
            // lblPacketsProcessed
            //
            this.lblPacketsProcessed.AutoSize = true;
            this.lblPacketsProcessed.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.lblPacketsProcessed.Location = new System.Drawing.Point(300, 25);
            this.lblPacketsProcessed.Name = "lblPacketsProcessed";
            this.lblPacketsProcessed.Size = new System.Drawing.Size(90, 15);
            this.lblPacketsProcessed.TabIndex = 3;
            this.lblPacketsProcessed.Text = "Processed: 0";
            //
            // lblDownloadRate
            //
            this.lblDownloadRate.AutoSize = true;
            this.lblDownloadRate.Font = new System.Drawing.Font("Segoe UI", 11F);
            this.lblDownloadRate.Location = new System.Drawing.Point(150, 70);
            this.lblDownloadRate.Name = "lblDownloadRate";
            this.lblDownloadRate.Size = new System.Drawing.Size(128, 20);
            this.lblDownloadRate.TabIndex = 2;
            this.lblDownloadRate.Text = "Download: 0 KB/s";
            //
            // lblUploadRate
            //
            this.lblUploadRate.AutoSize = true;
            this.lblUploadRate.Font = new System.Drawing.Font("Segoe UI", 11F);
            this.lblUploadRate.Location = new System.Drawing.Point(150, 40);
            this.lblUploadRate.Name = "lblUploadRate";
            this.lblUploadRate.Size = new System.Drawing.Size(110, 20);
            this.lblUploadRate.TabIndex = 1;
            this.lblUploadRate.Text = "Upload: 0 KB/s";
            //
            // lblConnectionStatus
            //
            this.lblConnectionStatus.AutoSize = true;
            this.lblConnectionStatus.Font = new System.Drawing.Font("Segoe UI", 11F, System.Drawing.FontStyle.Bold);
            this.lblConnectionStatus.Location = new System.Drawing.Point(10, 40);
            this.lblConnectionStatus.Name = "lblConnectionStatus";
            this.lblConnectionStatus.Size = new System.Drawing.Size(130, 20);
            this.lblConnectionStatus.TabIndex = 0;
            this.lblConnectionStatus.Text = "Status: Unknown";
            //
            // grpResourceUsage
            //
            this.grpResourceUsage.Controls.Add(this.lblMemoryUsage);
            this.grpResourceUsage.Controls.Add(this.lblThreadCount);
            this.grpResourceUsage.Controls.Add(this.lblHandleCount);
            this.grpResourceUsage.Location = new System.Drawing.Point(6, 196);
            this.grpResourceUsage.Name = "grpResourceUsage";
            this.grpResourceUsage.Size = new System.Drawing.Size(420, 80);
            this.grpResourceUsage.TabIndex = 7;
            this.grpResourceUsage.TabStop = false;
            this.grpResourceUsage.Text = "Resource Usage";
            //
            // lblMemoryUsage
            //
            this.lblMemoryUsage.AutoSize = true;
            this.lblMemoryUsage.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.lblMemoryUsage.Location = new System.Drawing.Point(10, 25);
            this.lblMemoryUsage.Name = "lblMemoryUsage";
            this.lblMemoryUsage.Size = new System.Drawing.Size(100, 15);
            this.lblMemoryUsage.TabIndex = 0;
            this.lblMemoryUsage.Text = "Memory: 0 MB";
            //
            // lblThreadCount
            //
            this.lblThreadCount.AutoSize = true;
            this.lblThreadCount.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.lblThreadCount.Location = new System.Drawing.Point(10, 45);
            this.lblThreadCount.Name = "lblThreadCount";
            this.lblThreadCount.Size = new System.Drawing.Size(80, 15);
            this.lblThreadCount.TabIndex = 1;
            this.lblThreadCount.Text = "Threads: 0";
            //
            // lblHandleCount
            //
            this.lblHandleCount.AutoSize = true;
            this.lblHandleCount.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.lblHandleCount.Location = new System.Drawing.Point(10, 65);
            this.lblHandleCount.Name = "lblHandleCount";
            this.lblHandleCount.Size = new System.Drawing.Size(80, 15);
            this.lblHandleCount.TabIndex = 2;
            this.lblHandleCount.Text = "Handles: 0";
            //
            // tabLog
            //
            this.tabLog.Controls.Add(this.txtLog);
            this.tabLog.Location = new System.Drawing.Point(4, 24);
            this.tabLog.Name = "tabLog";
            this.tabLog.Padding = new System.Windows.Forms.Padding(3);
            this.tabLog.Size = new System.Drawing.Size(972, 702);
            this.tabLog.TabIndex = 1;
            this.tabLog.Text = "Full Log";
            this.tabLog.UseVisualStyleBackColor = true;
            //
            // txtLog
            //
            this.txtLog.BackColor = System.Drawing.Color.Black;
            this.txtLog.Dock = System.Windows.Forms.DockStyle.Fill;
            this.txtLog.Font = new System.Drawing.Font("Consolas", 9F);
            this.txtLog.ForeColor = System.Drawing.Color.White;
            this.txtLog.Location = new System.Drawing.Point(3, 3);
            this.txtLog.Name = "txtLog";
            this.txtLog.ReadOnly = true;
            this.txtLog.ScrollBars = System.Windows.Forms.RichTextBoxScrollBars.Both;
            this.txtLog.Size = new System.Drawing.Size(966, 696);
            this.txtLog.TabIndex = 0;
            this.txtLog.WordWrap = false;
            //
            // tabInfo
            //
            this.tabInfo.Controls.Add(this.txtInfo);
            this.tabInfo.Location = new System.Drawing.Point(4, 24);
            this.tabInfo.Name = "tabInfo";
            this.tabInfo.Padding = new System.Windows.Forms.Padding(3);
            this.tabInfo.Size = new System.Drawing.Size(972, 702);
            this.tabInfo.TabIndex = 2;
            this.tabInfo.Text = "Research Notes";
            this.tabInfo.UseVisualStyleBackColor = true;
            //
            // txtInfo
            //
            this.txtInfo.Dock = System.Windows.Forms.DockStyle.Fill;
            this.txtInfo.Font = new System.Drawing.Font("Consolas", 9F);
            this.txtInfo.Location = new System.Drawing.Point(3, 3);
            this.txtInfo.Multiline = true;
            this.txtInfo.Name = "txtInfo";
            this.txtInfo.ReadOnly = true;
            this.txtInfo.ScrollBars = System.Windows.Forms.ScrollBars.Both;
            this.txtInfo.Size = new System.Drawing.Size(966, 696);
            this.txtInfo.TabIndex = 0;
            this.txtInfo.WordWrap = true;
            //
            // cboBackend
            //
            this.cboBackend.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.cboBackend.FormattingEnabled = true;
            this.cboBackend.Items.AddRange(new object[] {
            NetworkConditionSimulator.Models.SimulationBackend.LocalSimulation,
            NetworkConditionSimulator.Models.SimulationBackend.WinDivert,
            NetworkConditionSimulator.Models.SimulationBackend.WindowsFirewall});
            this.cboBackend.Location = new System.Drawing.Point(90, 4);
            this.cboBackend.Name = "cboBackend";
            this.cboBackend.Size = new System.Drawing.Size(230, 23);
            this.cboBackend.TabIndex = 8;
            this.cboBackend.SelectedIndexChanged += new System.EventHandler(this.cboBackend_SelectedIndexChanged);
            //
            // lblBackend
            //
            this.lblBackend.AutoSize = true;
            this.lblBackend.Location = new System.Drawing.Point(6, 7);
            this.lblBackend.Name = "lblBackend";
            this.lblBackend.Size = new System.Drawing.Size(85, 15);
            this.lblBackend.TabIndex = 9;
            this.lblBackend.Text = "Backend:";
            //
            // MainForm
            //
            this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(980, 730);
            this.Controls.Add(this.tabControl);
            this.MinimumSize = new System.Drawing.Size(850, 600);
            this.Name = "MainForm";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Text = "Network Condition Simulator - Research Tool";
            this.FormClosing += new System.Windows.Forms.FormClosingEventHandler(this.MainForm_FormClosing);
            this.tabControl.ResumeLayout(false);
            this.tabMain.ResumeLayout(false);
            this.splitContainerMain.Panel1.ResumeLayout(false);
            this.splitContainerMain.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.splitContainerMain)).EndInit();
            this.splitContainerMain.ResumeLayout(false);
            this.grpAdapter.ResumeLayout(false);
            this.grpAdapter.PerformLayout();
            this.grpConditions.ResumeLayout(false);
            this.grpConditions.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numCorruption)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numInterruptDuration)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numInterruptInterval)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numPacketLoss)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numJitter)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numLatency)).EndInit();
            this.grpWinDivertOptions.ResumeLayout(false);
            this.grpWinDivertOptions.PerformLayout();
            this.grpLocalSimulation.ResumeLayout(false);
            this.grpLocalSimulation.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numLocalSimPort)).EndInit();
            this.grpFirewallOptions.ResumeLayout(false);
            this.grpFirewallOptions.PerformLayout();
            this.grpControls.ResumeLayout(false);
            this.grpControls.PerformLayout();
            this.grpMonitoring.ResumeLayout(false);
            this.grpMonitoring.PerformLayout();
            this.grpResourceUsage.ResumeLayout(false);
            this.grpResourceUsage.PerformLayout();
            this.tabLog.ResumeLayout(false);
            this.tabInfo.ResumeLayout(false);
            this.tabInfo.PerformLayout();
            this.ResumeLayout(false);
        }

        private System.Windows.Forms.TabControl tabControl;
        private System.Windows.Forms.TabPage tabMain;
        private System.Windows.Forms.SplitContainer splitContainerMain;
        private System.Windows.Forms.GroupBox grpAdapter;
        private System.Windows.Forms.Button btnDetectPorts;
        private System.Windows.Forms.ComboBox cboAdapter;
        private System.Windows.Forms.Label lblAdapter;
        private System.Windows.Forms.TextBox txtAdapterInfo;
        private System.Windows.Forms.GroupBox grpConditions;
        private System.Windows.Forms.NumericUpDown numCorruption;
        private System.Windows.Forms.Label lblCorruption;
        private System.Windows.Forms.CheckBox chkInterruptConnection;
        private System.Windows.Forms.NumericUpDown numInterruptDuration;
        private System.Windows.Forms.Label lblInterruptDuration;
        private System.Windows.Forms.NumericUpDown numInterruptInterval;
        private System.Windows.Forms.Label lblInterruptInterval;
        private System.Windows.Forms.NumericUpDown numPacketLoss;
        private System.Windows.Forms.Label lblPacketLoss;
        private System.Windows.Forms.NumericUpDown numJitter;
        private System.Windows.Forms.Label lblJitter;
        private System.Windows.Forms.NumericUpDown numLatency;
        private System.Windows.Forms.Label lblLatency;
        private System.Windows.Forms.GroupBox grpWinDivertOptions;
        private System.Windows.Forms.CheckBox chkUseWinDivert;
        private System.Windows.Forms.TextBox txtFilter;
        private System.Windows.Forms.Label lblFilter;
        private System.Windows.Forms.GroupBox grpLocalSimulation;
        private System.Windows.Forms.Label lblLocalSimInfo;
        private System.Windows.Forms.Label lblLocalSimPort;
        private System.Windows.Forms.NumericUpDown numLocalSimPort;
        private System.Windows.Forms.CheckBox chkRejectExternal;
        private System.Windows.Forms.GroupBox grpFirewallOptions;
        private System.Windows.Forms.Label lblFirewallInfo;
        private System.Windows.Forms.GroupBox grpControls;
        private System.Windows.Forms.Button btnExportDiagnostics;
        private System.Windows.Forms.Button btnEmergencyRestore;
        private System.Windows.Forms.Button btnStop;
        private System.Windows.Forms.Button btnStart;
        private System.Windows.Forms.Label lblSimulationStatus;
        private System.Windows.Forms.Label lblStatusLabel;
        private System.Windows.Forms.Label lblBackendStatus;
        private System.Windows.Forms.Label lblAdminStatus;
        private System.Windows.Forms.Label lblDriverStatus;
        private System.Windows.Forms.GroupBox grpMonitoring;
        private System.Windows.Forms.Label lblQueueSize;
        private System.Windows.Forms.Label lblBytesProcessed;
        private System.Windows.Forms.Label lblPacketsCorrupted;
        private System.Windows.Forms.Label lblPacketsDropped;
        private System.Windows.Forms.Label lblPacketsDelayed;
        private System.Windows.Forms.Label lblPacketsProcessed;
        private System.Windows.Forms.Label lblDownloadRate;
        private System.Windows.Forms.Label lblUploadRate;
        private System.Windows.Forms.Label lblConnectionStatus;
        private System.Windows.Forms.GroupBox grpResourceUsage;
        private System.Windows.Forms.Label lblMemoryUsage;
        private System.Windows.Forms.Label lblThreadCount;
        private System.Windows.Forms.Label lblHandleCount;
        private System.Windows.Forms.TabPage tabLog;
        private System.Windows.Forms.RichTextBox txtLog;
        private System.Windows.Forms.TabPage tabInfo;
        private System.Windows.Forms.TextBox txtInfo;
        private System.Windows.Forms.ToolTip toolTip;
        private System.Windows.Forms.ComboBox cboBackend;
        private System.Windows.Forms.Label lblBackend;
    }
}