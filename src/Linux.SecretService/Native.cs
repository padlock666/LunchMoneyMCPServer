using System.Runtime.InteropServices;

namespace Linux.SecretService;

internal static class Native
{
    private const string Secret = "libsecret-1.so.0";
    private const string GLib = "libglib-2.0.so.0";
    private const string GObject = "libgobject-2.0.so.0";
    private const string Gio = "libgio-2.0.so.0";

    // GLib keeps these function pointers for the lifetime of each attributes table.
    private static readonly nint GLibModule = NativeLibrary.Load(GLib);
    internal static readonly nint StringHash = NativeLibrary.GetExport(GLibModule, "g_str_hash");
    internal static readonly nint StringEqual = NativeLibrary.GetExport(GLibModule, "g_str_equal");
    internal static readonly nint Free = NativeLibrary.GetExport(GLibModule, "g_free");

    [DllImport(GLib)] internal static extern nint g_hash_table_new_full(nint hash, nint equal, nint keyDestroy, nint valueDestroy);
    [DllImport(GLib)] internal static extern nint g_strdup([MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(GLib)] internal static extern int g_hash_table_insert(nint table, nint key, nint value);
    [DllImport(GLib)] internal static extern void g_hash_table_unref(nint table);
    [DllImport(GLib)] internal static extern void g_list_free(nint list);
    [DllImport(GObject)] internal static extern void g_object_unref(nint obj);
    [DllImport(Gio)] internal static extern nint g_cancellable_new();
    [DllImport(Gio)] internal static extern void g_cancellable_cancel(nint cancellable);
    [DllImport(Secret)] internal static extern nuint secret_service_get_type();
    [DllImport(Secret)] internal static extern nint secret_service_open_sync(nuint type, [MarshalAs(UnmanagedType.LPUTF8Str)] string busName,
        int flags, nint cancellable, nint error);
    [DllImport(Secret)] internal static extern nint secret_service_search_sync(nint service, nint schema, nint attributes,
        int flags, nint cancellable, nint error);
    [DllImport(Secret)] internal static extern int secret_item_get_locked(nint item);
    [DllImport(Secret)] internal static extern int secret_item_load_secret_sync(nint item, nint cancellable, nint error);
    [DllImport(Secret)] internal static extern nint secret_item_get_secret(nint item);
    [DllImport(Secret)] internal static extern nint secret_value_get(nint value, out nuint length);
    [DllImport(Secret)] internal static extern void secret_value_unref(nint value);
}
