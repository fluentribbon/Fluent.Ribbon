namespace Fluent.Tests.Helper;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;

internal sealed class AutomationEventRecorder : IDisposable
{
    private const int TimeoutMilliseconds = 10000;
    private const int PollIntervalMilliseconds = 10;

    // An external client avoids duplicate managed/native notifications from in-process UI Automation.
    private const string ClientScript = @"
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, WindowsBase
Add-Type -ReferencedAssemblies UIAutomationClient, UIAutomationTypes, WindowsBase -TypeDefinition @'
using System;
using System.Text;
using System.Threading;
using System.Windows.Automation;

public static class AutomationRecorderClient
{
    public static void Run(long handle, string eventIds)
    {
        var thread = new Thread(() => Record(new IntPtr(handle), eventIds));
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        thread.Join();
    }

    private static void Record(IntPtr handle, string eventIds)
    {
        var processId = AutomationElement.FromHandle(handle).Current.ProcessId;
        var root = AutomationElement.RootElement;
        var openMenus = 0;
        var ids = eventIds.Split(',');
        var events = new AutomationEvent[ids.Length];
        var request = new CacheRequest();
        request.Add(AutomationElement.NameProperty);
        request.Add(AutomationElement.ControlTypeProperty);
        request.Add(AutomationElement.ProcessIdProperty);
        AutomationEventHandler handler = (sender, args) =>
        {
            try
            {
                var source = sender as AutomationElement;
                if (source != null && source.Cached.ProcessId != processId)
                {
                    return;
                }

                // Anonymous close events are relevant only while this process has an open menu.
                if (source == null && Volatile.Read(ref openMenus) == 0)
                {
                    return;
                }

                // MenuClosed can arrive without a sender or be retargeted to the owner.
                if (args.EventId == AutomationElement.MenuOpenedEvent
                    && (source == null || source.Cached.ControlType != ControlType.Menu))
                {
                    return;
                }

                if (args.EventId == AutomationElement.MenuOpenedEvent)
                {
                    Interlocked.Increment(ref openMenus);
                }
                else if (args.EventId == AutomationElement.MenuClosedEvent && Volatile.Read(ref openMenus) > 0)
                {
                    Interlocked.Decrement(ref openMenus);
                }

                Console.WriteLine(""E\t"" + Encode(source == null ? null : source.Cached.Name) + ""\t"" + args.EventId.Id);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
            }
        };
        AutomationPropertyChangedEventHandler propertyHandler = (sender, args) =>
        {
            try
            {
                var source = (AutomationElement)sender;
                if (source.Cached.ProcessId == processId)
                {
                    Console.WriteLine(""P\t"" + Encode(source.Cached.Name) + ""\t"" + args.OldValue + ""\t"" + args.NewValue);
                }
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
            }
        };

        using (request.Activate())
        {
            for (var i = 0; i < events.Length; i++)
            {
                events[i] = AutomationEvent.LookupById(int.Parse(ids[i]));
                Automation.AddAutomationEventHandler(events[i], root, TreeScope.Subtree, handler);
            }

            Automation.AddAutomationPropertyChangedEventHandler(root, TreeScope.Subtree, propertyHandler, SelectionItemPattern.IsSelectedProperty);
        }

        Console.WriteLine(""Ready"");
        Console.ReadLine();

        foreach (var eventId in events)
        {
            Automation.RemoveAutomationEventHandler(eventId, root, handler);
        }

        Automation.RemoveAutomationPropertyChangedEventHandler(root, propertyHandler);
    }

    private static string Encode(string value)
    {
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? string.Empty));
    }
}
'@
";

    private readonly ConcurrentQueue<KeyValuePair<string, AutomationEvent>> events = new();
    private readonly ConcurrentQueue<KeyValuePair<string, AutomationPropertyChangedEventArgs>> propertyChanges = new();
    private readonly ConcurrentQueue<string> errors = new();
    private readonly Process process;
    private bool ready;

    internal AutomationEventRecorder(Window window, params AutomationEvent[] eventIds)
    {
        var handle = new WindowInteropHelper(window).Handle.ToInt64();
        var script = ClientScript + string.Format(CultureInfo.InvariantCulture, "[AutomationRecorderClient]::Run({0}, '{1}')",
            handle, string.Join(",", eventIds.Select(x => x.Id)));
        this.process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = "-NoLogo -NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };
        this.process.OutputDataReceived += this.OnOutputDataReceived;
        this.process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                this.errors.Enqueue(e.Data);
            }
        };
        this.process.Start();
        this.process.BeginOutputReadLine();
        this.process.BeginErrorReadLine();

        try
        {
            WaitFor(() =>
            {
                this.ThrowIfFaulted();
                return Volatile.Read(ref this.ready);
            });
        }
        catch
        {
            this.Dispose();
            throw;
        }
    }

    internal AutomationEvent[] GetEvents(string name)
    {
        this.ThrowIfFaulted();
        return this.events.Where(x => x.Key == name || (x.Key.Length == 0 && x.Value == AutomationElementIdentifiers.MenuClosedEvent))
                   .Select(x => x.Value).ToArray();
    }

    internal AutomationPropertyChangedEventArgs[] GetPropertyChanges(string name)
    {
        this.ThrowIfFaulted();
        return this.propertyChanges.Where(x => x.Key == name).Select(x => x.Value).ToArray();
    }

    internal static void WaitFor(Func<bool> condition)
    {
        var stopwatch = Stopwatch.StartNew();
        while (condition() == false)
        {
            if (stopwatch.ElapsedMilliseconds >= TimeoutMilliseconds)
            {
                throw new TimeoutException("Timed out waiting for UI Automation.");
            }

            UIHelper.DoEvents();
            Thread.Sleep(PollIntervalMilliseconds);
        }
    }

    public void Dispose()
    {
        try
        {
            if (this.process.HasExited == false)
            {
                this.process.StandardInput.WriteLine();
                WaitFor(() => this.process.HasExited);
            }

            this.process.WaitForExit();
        }
        finally
        {
            if (this.process.HasExited == false)
            {
                this.process.Kill();
                this.process.WaitForExit();
            }

            this.process.Dispose();
        }
    }

    private void ThrowIfFaulted()
    {
        if (this.errors.IsEmpty == false)
        {
            throw new InvalidOperationException("UI Automation client error: " + string.Join(Environment.NewLine, this.errors));
        }

        if (this.process.HasExited)
        {
            this.process.WaitForExit();
            throw new InvalidOperationException("UI Automation client exited with code " + this.process.ExitCode.ToString(CultureInfo.InvariantCulture)
                                                + ": " + string.Join(Environment.NewLine, this.errors));
        }
    }

    private void OnOutputDataReceived(object sender, DataReceivedEventArgs e)
    {
        if (e.Data == "Ready")
        {
            Volatile.Write(ref this.ready, true);
        }
        else if (e.Data?.Split('\t') is { Length: >= 3 } parts)
        {
            var name = Encoding.UTF8.GetString(Convert.FromBase64String(parts[1]));
            if (parts[0] == "E")
            {
                this.events.Enqueue(new KeyValuePair<string, AutomationEvent>(name, AutomationEvent.LookupById(int.Parse(parts[2], CultureInfo.InvariantCulture))));
            }
            else if (parts[0] == "P" && parts.Length == 4)
            {
                this.propertyChanges.Enqueue(new KeyValuePair<string, AutomationPropertyChangedEventArgs>(name,
                    new AutomationPropertyChangedEventArgs(SelectionItemPatternIdentifiers.IsSelectedProperty, bool.Parse(parts[2]), bool.Parse(parts[3]))));
            }
        }
    }
}
