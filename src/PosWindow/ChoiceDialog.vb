' Kotak pesan kecil berbahasa Indonesia dengan dua tombol. MessageBox bawaan menulis tombolnya
' dalam bahasa Windows (Yes/No), jadi dibuat sendiri. Teks sesedikit mungkin.
Option Strict On
Option Explicit On

Imports System
Imports System.Drawing
Imports System.Windows.Forms

Friend Class ChoiceDialog
    Inherits Form

    Protected ReadOnly MessageLabel As Label
    Protected ReadOnly PrimaryButton As Button
    Protected ReadOnly SecondaryButton As Button

    ' primary → DialogResult.Yes, secondary → DialogResult.No, ditutup lewat X → DialogResult.Cancel.
    Friend Sub New(message As String, primaryText As String, secondaryText As String)
        Text = "GamaPOS"
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        ShowInTaskbar = True
        StartPosition = FormStartPosition.CenterScreen
        AutoScaleMode = AutoScaleMode.Dpi
        Font = SystemFonts.MessageBoxFont
        Padding = New Padding(20)
        AutoSize = True
        AutoSizeMode = AutoSizeMode.GrowAndShrink
        Try
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath)
        Catch
        End Try

        Dim layout As New TableLayoutPanel() With {
            .ColumnCount = 1, .RowCount = 2, .AutoSize = True,
            .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Dock = DockStyle.Fill}
        MessageLabel = New Label() With {
            .Text = message, .AutoSize = True, .MaximumSize = New Size(420, 0),
            .Margin = New Padding(0, 0, 0, 18)}
        Dim buttons As New FlowLayoutPanel() With {
            .FlowDirection = FlowDirection.RightToLeft, .AutoSize = True,
            .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Anchor = AnchorStyles.Right, .Margin = New Padding(0)}
        SecondaryButton = New Button() With {
            .Text = secondaryText, .AutoSize = True, .Padding = New Padding(10, 4, 10, 4), .Margin = New Padding(8, 0, 0, 0)}
        PrimaryButton = New Button() With {
            .Text = primaryText, .AutoSize = True, .Padding = New Padding(10, 4, 10, 4), .Margin = New Padding(8, 0, 0, 0)}
        AddHandler PrimaryButton.Click, AddressOf OnPrimaryClick
        AddHandler SecondaryButton.Click, AddressOf OnSecondaryClick
        buttons.Controls.Add(SecondaryButton)
        buttons.Controls.Add(PrimaryButton)
        layout.Controls.Add(MessageLabel, 0, 0)
        layout.Controls.Add(buttons, 0, 1)
        Controls.Add(layout)
        AcceptButton = PrimaryButton
        DialogResult = DialogResult.Cancel
    End Sub

    Protected Overridable Sub OnPrimaryClick(sender As Object, e As EventArgs)
        DialogResult = DialogResult.Yes
        Close()
    End Sub

    Protected Overridable Sub OnSecondaryClick(sender As Object, e As EventArgs)
        DialogResult = DialogResult.No
        Close()
    End Sub

End Class
