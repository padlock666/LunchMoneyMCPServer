using System.Runtime.InteropServices;

namespace Linux.SecretService;

public sealed class SecretUnavailableException() : Exception("Credential unavailable.");

public static class SecretLookup
{
    /// <summary>Reads one unlocked item. The caller owns the returned bytes and must clear them after use.</summary>
    public static Task<byte[]> ReadAsync(string application, string profile, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(application) || application.Contains('\0')
            || string.IsNullOrWhiteSpace(profile) || profile.Contains('\0'))
            throw new ArgumentException("Invalid secret selector.");
        return Task.Run(() => Read(application, profile, cancellationToken), cancellationToken);
    }

    private static byte[] Read(string application, string profile, CancellationToken token)
    {
        var address = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
        if (!OperatingSystem.IsLinux() || address is null || !address.StartsWith("unix:", StringComparison.Ordinal)
            || address.Contains(';') || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("G_DBUS_DEBUG")))
            throw new SecretUnavailableException();

        try
        {
            using var cancel = new Owned(Native.g_cancellable_new(), Native.g_object_unref);
            using var registration = token.Register(() => Native.g_cancellable_cancel(cancel.Pointer));
            // A fresh proxy per lookup avoids sharing item and secret caches across calls or rotation.
            using var service = new Owned(Native.secret_service_open_sync(Native.secret_service_get_type(),
                "org.freedesktop.secrets", 0, cancel.Pointer, 0), Native.g_object_unref);
            using var attributes = new Owned(Native.g_hash_table_new_full(Native.StringHash, Native.StringEqual,
                Native.Free, Native.Free), Native.g_hash_table_unref);
            Native.g_hash_table_insert(attributes.Pointer, Native.g_strdup("application"), Native.g_strdup(application));
            Native.g_hash_table_insert(attributes.Pointer, Native.g_strdup("profile"), Native.g_strdup(profile));

            const int searchAll = 2;
            using var matches = new Owned(Native.secret_service_search_sync(service.Pointer, 0, attributes.Pointer,
                searchAll, cancel.Pointer, 0), FreeItems);
            // GList nodes contain data, next, prev. Each item in the returned list owns one reference.
            if (Marshal.ReadIntPtr(matches.Pointer, IntPtr.Size) != 0)
                throw new SecretUnavailableException();
            var item = Marshal.ReadIntPtr(matches.Pointer);
            if (Native.secret_item_get_locked(item) != 0 || Native.secret_item_load_secret_sync(item, cancel.Pointer, 0) == 0)
                throw new SecretUnavailableException();

            using var secret = new Owned(Native.secret_item_get_secret(item), Native.secret_value_unref);
            var data = Native.secret_value_get(secret.Pointer, out var length);
            token.ThrowIfCancellationRequested();
            if (data == 0 || length is 0 or > 16384)
                throw new SecretUnavailableException();
            var bytes = new byte[(int)length];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            return bytes;
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            throw new OperationCanceledException(token);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or TypeInitializationException)
        {
            throw new SecretUnavailableException();
        }
    }

    private static void FreeItems(nint list)
    {
        for (var node = list; node != 0; node = Marshal.ReadIntPtr(node, IntPtr.Size))
            Native.g_object_unref(Marshal.ReadIntPtr(node));
        Native.g_list_free(list);
    }

    private sealed class Owned(nint pointer, Action<nint> release) : IDisposable
    {
        public nint Pointer { get; } = pointer != 0 ? pointer : throw new SecretUnavailableException();
        public void Dispose() => release(Pointer);
    }
}
