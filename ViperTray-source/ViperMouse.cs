namespace ViperTray;

internal readonly record struct MouseStatus(bool Detected, bool? Wired, int? Battery, bool? Charging, Dpi? Dpi)
{
    public bool Responding => Battery is not null || Dpi is not null;
}

internal readonly record struct DpiResult(bool Applied, string Message, MouseStatus Status);

// Called serially by the tray. HID requests and their responses share a device buffer.
internal sealed class ViperMouse
{
    private static readonly byte[] Transactions = [0x3F, 0xFF, 0x1F];
    private HidInterface? lastDevice;
    private byte lastTransaction;

    public MouseStatus ReadStatus() => Locate(requireDpi: false).Status;

    public DpiResult ApplyDpi(Dpi requested)
    {
        if (!requested.IsValid)
            throw new ArgumentOutOfRangeException(nameof(requested));

        var (device, transaction, status) = Locate(requireDpi: true);
        if (device is null)
            return new(false, "暂时无法读取 DPI。请唤醒鼠标后重试。", status);
        if (status.Dpi == requested)
            return new(true, $"当前已是 {requested} DPI。", status);

        using WindowsHid? hid = WindowsHid.Open(device);
        if (hid is null)
            return new(false, "鼠标已断开。请重新连接后重试。", ReadStatus());

        var command = RazerReport.SetDpi;
        byte[] request = RazerReport.Create(hid.ReportLength, transaction, command, requested);
        if (!hid.Send(request))
            return new(false, "Windows 未能发送 DPI 设置。", ReadStatus());

        // Even if the write acknowledgement is lost, a successful read-back confirms the value.
        Thread.Sleep(30);
        hid.Receive(new byte[hid.ReportLength]);
        Dpi? actual = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            actual = ReadDpi(hid, transaction);
            if (actual == requested)
                return new(true, $"已应用 {actual} DPI。", status with { Dpi = actual });
            Thread.Sleep(35);
        }

        string message = actual is Dpi value
            ? $"请求 {requested} DPI，鼠标回读为 {value} DPI。"
            : "已发送设置，暂时无法从鼠标确认当前 DPI。";
        return new(false, message, status with { Dpi = actual });
    }

    private (HidInterface? Device, byte Transaction, MouseStatus Status) Locate(bool requireDpi)
    {
        IReadOnlyList<HidInterface> devices = WindowsHid.FindVipers();
        if (devices.Count == 0)
        {
            lastDevice = null;
            return (null, 0, new(false, null, null, null, null));
        }

        (HidInterface? Device, byte Transaction, MouseStatus Status) partial =
            (null, 0, new(true, null, null, null, null));
        foreach (HidInterface device in devices.OrderByDescending(device => device.Wired)
                     .ThenByDescending(device => device == lastDevice))
        {
            using WindowsHid? hid = WindowsHid.Open(device);
            if (hid is null)
                continue;

            var transactions = device == lastDevice
                ? Transactions.Prepend(lastTransaction).Distinct()
                : Transactions;
            foreach (byte transaction in transactions)
            {
                byte[]? battery = Query(hid, transaction, RazerReport.Battery, 2);
                Dpi? dpi = ReadDpi(hid, transaction);
                if (battery is null && dpi is null)
                    continue;

                bool? charging = null;
                if (battery is not null && Query(hid, transaction, RazerReport.Charging, 2) is byte[] reply)
                    charging = RazerReport.ReadCharging(reply);

                var status = new MouseStatus(true, device.Wired,
                    battery is null ? null : RazerReport.ReadBattery(battery), charging, dpi);
                if (dpi is not null && (requireDpi || battery is not null))
                {
                    lastDevice = device;
                    lastTransaction = transaction;
                    return (device, transaction, status);
                }

                if (!partial.Status.Responding || (partial.Status.Battery is null && status.Battery is not null))
                    partial = (device, transaction, status);
            }
        }

        if (partial.Device is not null)
        {
            lastDevice = partial.Device;
            lastTransaction = partial.Transaction;
        }
        return (requireDpi ? null : partial.Device, partial.Transaction, partial.Status);
    }

    private static Dpi? ReadDpi(WindowsHid hid, byte transaction)
    {
        if (Query(hid, transaction, RazerReport.GetDpi, 5) is not byte[] reply)
            return null;
        Dpi dpi = RazerReport.ReadDpi(reply);
        return dpi.IsValid ? dpi : null;
    }

    private static byte[]? Query(WindowsHid hid, byte transaction, RazerCommand command, int minimumPayload)
    {
        if (!hid.Send(RazerReport.Create(hid.ReportLength, transaction, command)))
            return null;

        var response = new byte[hid.ReportLength];
        for (int attempt = 0; attempt < 3; attempt++)
        {
            Thread.Sleep(attempt == 0 ? 20 : 30);
            Array.Clear(response);
            if (hid.Receive(response) && RazerReport.Matches(response, command, minimumPayload))
                return response;
        }
        return null;
    }
}
