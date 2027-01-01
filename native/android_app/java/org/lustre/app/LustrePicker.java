package org.lustre.app;

import android.app.Activity;
import android.content.ClipData;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Bundle;
import android.os.ParcelFileDescriptor;
import android.provider.OpenableColumns;
import android.provider.DocumentsContract;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.util.ArrayList;

/** Android's own file chooser. An app may read what the user chose, but not under a path, which Unity and Wwise need: so the file is copied into a folder of
 *  the app's. No permission is asked for. PcFilePicker starts it and looks at the fields below; one choice at a time, of one file or of several. */
public class LustrePicker extends Activity {
    public static volatile boolean busy;
    public static volatile String path, problem;             // the copies, a line for each; what was wrong with one (both null: nothing was chosen)
    public static volatile long done, size;                  // bytes copied so far, of how many (-1: not known), of all that were chosen
    static volatile boolean stop, many;
    static File to;
    static final long SPARE = 200L << 20;
    static final LustreBytes.Steps STEPS = new LustreBytes.Steps() {
        public boolean stopped() { return stop; }
        public void copied(long bytes) { done += bytes; }
    };

    public static boolean open(Activity from, String folder, boolean several) {
        if (busy) return false;
        busy = true; stop = false; many = several; path = problem = null; done = 0; size = -1; to = new File(folder);
        try { from.startActivity(new Intent(from, LustrePicker.class)); }
        catch (RuntimeException e) { problem = "Android opened no file chooser: " + e.getMessage(); busy = false; return false; }
        return true;
    }
    public static void cancel() { stop = true; }

    boolean asked;

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        if (state != null || !busy || asked) { if (!busy) finish(); return; }
        asked = true;
        try { startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("*/*").putExtra(Intent.EXTRA_ALLOW_MULTIPLE, many)
                .putExtra(DocumentsContract.EXTRA_INITIAL_URI, DocumentsContract.buildDocumentUri("com.android.externalstorage.documents", "primary:Download")), 1); }
        catch (RuntimeException e) { problem = "This phone has no file chooser."; busy = false; finish(); }
    }

    @Override protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        ArrayList<Uri> all = new ArrayList<>();
        if (result == RESULT_OK && data != null) {
            ClipData several = data.getClipData();           // (one alone comes as getData)
            if (several != null) for (int n = 0; n < several.getItemCount(); n++) all.add(several.getItemAt(n).getUri());
            else if (data.getData() != null) all.add(data.getData());
        }
        if (all.isEmpty()) {
            busy = false;
            finish();
            return;
        }
        new Thread(() -> {
            try { copy(all); } catch (RuntimeException e) { wrong("The files could not be copied: " + e.getMessage()); }
            finally {
                busy = false;
                runOnUiThread(this::finish);
            }
        }, "Lustre file copy").start();
    }

    static void wrong(String why) { problem = problem == null ? why : problem + "\n" + why; }

    void copy(ArrayList<Uri> all) {
        String[] names = new String[all.size()];
        long[] sizes = new long[names.length];
        long sum = 0;
        boolean known = true;
        for (int n = 0; n < names.length; n++) {
            sizes[n] = -1;
            try (Cursor c = getApplicationContext().getContentResolver().query(all.get(n), new String[] { OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE }, null, null, null)) {
                if (c != null && c.moveToFirst()) { names[n] = c.getString(0); if (!c.isNull(1)) sizes[n] = c.getLong(1); }
            }
            if (sizes[n] < 0) known = false; else sum += sizes[n];
        }
        size = known ? sum : -1;
        // Temporary URI grants belong to this Activity. Open every selected file before finishing it.
        ArrayList<ParcelFileDescriptor> opened = new ArrayList<>();
        try {
            for (Uri uri : all) {
                if (stop) break;
                ParcelFileDescriptor descriptor = null;
                try {
                    descriptor = getContentResolver().openFileDescriptor(uri, "r");
                    if (descriptor == null) wrong("The selected document could not be opened.");
                } catch (Exception e) { wrong("The file could not be opened: " + e.getMessage()); }
                opened.add(descriptor);
            }
            runOnUiThread(this::finish);
            for (int n = 0; n < opened.size() && !stop; n++)
                if (opened.get(n) != null) copy(opened.get(n), names[n], sizes[n]);
        } finally {
            for (ParcelFileDescriptor descriptor : opened)
                if (descriptor != null) try { descriptor.close(); } catch (java.io.IOException ignored) {}
        }
    }

    void copy(ParcelFileDescriptor p, String name, long size) {
        File part = null;
        long before = done;
        try {
            name = name == null ? "file" : name.replaceAll("[/\\\\\\x00-\\x1f]", "_");
            if (name.startsWith(".")) name = "_" + name;
            to.mkdirs();
            for (int n = 2; new File(to, name).exists(); n++) name = n + " " + name.replaceFirst("^\\d+ ", "");     // (two folders can hold files of one name)
            long room = to.getUsableSpace();
            if (size > 0 && room < size + SPARE) {
                wrong("There is not enough room: " + name + " needs " + (size >> 20) + " MB, and " + (room >> 20) + " MB are free.");
                return;
            }
            part = new File(to, name + ".coming");
            try (FileInputStream i = new ParcelFileDescriptor.AutoCloseInputStream(p); FileOutputStream o = new FileOutputStream(part)) {
                LustreBytes.copy(i, o, size, to, SPARE, STEPS);
                if (!stop && p.canDetectErrors()) p.checkError();        // (a pipe whose other end broke off)
                o.getFD().sync();
            }
            if (stop) return;
            if (size >= 0 && done - before != size) { wrong(name + " could not be read to its end (" + (done - before >> 20) + " of " + (size >> 20) + " MB)."); return; }
            File whole = new File(to, name);
            if (!part.renameTo(whole)) { wrong("The copy could not get its name: " + whole); return; }
            part = null;
            path = path == null ? whole.getPath() : path + "\n" + whole.getPath();
        } catch (Exception e) { wrong("The file could not be copied: " + e.getMessage()); }
        finally { if (part != null) part.delete(); }
    }
}
