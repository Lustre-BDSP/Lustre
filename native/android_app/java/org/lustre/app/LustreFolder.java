package org.lustre.app;

import android.app.Activity;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Bundle;
import android.os.ParcelFileDescriptor;
import android.provider.DocumentsContract;
import android.provider.DocumentsContract.Document;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.util.ArrayList;

/** Android's own folder chooser, for the folder of a Switch game's files. As with LustrePicker, what the user chose has no path the readers could open: it is copied into a
 *  folder of the app's. Of such a game Lustre needs a small part, so only the parts asked for are copied (paths below the folder that holds them, which may lie up to
 *  three folders deeper than the chosen one). PcAndroid starts it and looks at the fields below; one choice at a time. */
public class LustreFolder extends Activity {
    public static volatile boolean busy;
    public static volatile String path, problem;             // the copy; why there is none (both null: nothing was chosen)
    public static volatile long done, size;                  // bytes copied so far, of how many (-1: still looking, or not known)
    static volatile boolean stop;
    static File to;
    static String[] parts;
    static final int DEEP = 3;
    static final long SPARE = 200L << 20;
    static final LustreBytes.Steps STEPS = new LustreBytes.Steps() {
        public boolean stopped() { return stop; }
        public void copied(long bytes) { done += bytes; }
    };

    /** parts: the files and folders to copy, a line for each. room: bytes that have to stay free besides the copy. */
    public static boolean open(Activity from, String folder, String wanted, long room) {
        if (busy) return false;
        busy = true; stop = false; path = problem = null; done = 0; size = -1; to = new File(folder); parts = wanted.split("\n"); spare = Math.max(SPARE, room);
        try { from.startActivity(new Intent(from, LustreFolder.class)); }
        catch (RuntimeException e) { problem = "Android opened no folder chooser: " + e.getMessage(); busy = false; return false; }
        return true;
    }
    static long spare;
    public static void cancel() { stop = true; }

    boolean asked;

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        if (state != null || !busy || asked) { if (!busy) finish(); return; }
        asked = true;
        try { startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE)
                .putExtra(DocumentsContract.EXTRA_INITIAL_URI, DocumentsContract.buildDocumentUri("com.android.externalstorage.documents", "primary:Download")), 1); }
        catch (RuntimeException e) { problem = "This phone has no folder chooser."; busy = false; finish(); }
    }

    @Override protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        Uri tree = result == RESULT_OK && data != null ? data.getData() : null;
        if (tree == null) busy = false;
        else new Thread(() -> {
            try { copy(tree); }
            catch (IOException | RuntimeException e) { problem = "The folder could not be copied: " + e.getMessage(); }
            busy = false;
        }, "Lustre folder copy").start();
        finish();
    }

    static final class Entry { String id, name; boolean folder; long bytes; }
    static final class Item { String id; File to; long bytes; }

    ArrayList<Entry> list(Uri tree, String id) throws IOException {
        ArrayList<Entry> all = new ArrayList<>();
        try (Cursor c = getApplicationContext().getContentResolver().query(DocumentsContract.buildChildDocumentsUriUsingTree(tree, id),
                new String[] { Document.COLUMN_DOCUMENT_ID, Document.COLUMN_DISPLAY_NAME, Document.COLUMN_MIME_TYPE, Document.COLUMN_SIZE }, null, null, null)) {
            if (c == null) throw new IOException("the folder tells nothing about its files");
            while (c.moveToNext()) {
                Entry e = new Entry();
                e.id = c.getString(0); e.name = c.getString(1); e.folder = Document.MIME_TYPE_DIR.equals(c.getString(2)); e.bytes = c.isNull(3) ? -1 : c.getLong(3);     // (-1: Android does not know)
                if (e.name != null && !e.name.isEmpty() && !e.name.startsWith(".") && e.name.indexOf('/') < 0) all.add(e);
            }
        }
        return all;
    }

    static Entry find(ArrayList<Entry> in, String name) { for (Entry e : in) if (e.name.equals(name)) return e; return null; }

    /** The entry at a path below a folder whose entries are known, or null. */
    Entry at(Uri tree, ArrayList<Entry> in, String way) throws IOException {
        String[] names = way.split("/");
        Entry e = null;
        for (int n = 0; n < names.length; n++) {
            e = find(n == 0 ? in : list(tree, e.id), names[n]);
            if (e == null || n < names.length - 1 && !e.folder) return null;
        }
        return e;
    }

    void take(Uri tree, Entry e, File as, ArrayList<Item> all) throws IOException {
        if (stop) return;
        if (e.folder) { for (Entry f : list(tree, e.id)) take(tree, f, new File(as, f.name), all); return; }
        Item i = new Item();
        i.id = e.id; i.to = as; i.bytes = e.bytes;
        all.add(i);
    }

    /** The files wanted, from the first folder that has one of the parts. */
    boolean look(Uri tree, String id, File as, int deep, ArrayList<Item> all) throws IOException {
        ArrayList<Entry> in = list(tree, id);
        for (String part : parts) {
            Entry e = at(tree, in, part);
            if (e != null) take(tree, e, new File(as, part), all);
        }
        if (!all.isEmpty()) return true;
        if (deep > 0) for (Entry e : in) if (e.folder && !stop && look(tree, e.id, as, deep - 1, all)) return true;
        return false;
    }

    static void remove(File f) {
        File[] in = f.listFiles();
        if (in != null) for (File g : in) remove(g);
        f.delete();
    }

    void copy(Uri tree) throws IOException {
        ArrayList<Item> all = new ArrayList<>();
        File coming = new File(to.getPath() + ".coming");           // (its name says whether it is whole)
        if (!look(tree, DocumentsContract.getTreeDocumentId(tree), coming, DEEP, all)) { if (!stop) problem = "This is not the folder of a game Lustre can read."; return; }
        long sum = 0;
        boolean known = true;
        for (Item i : all) if (i.bytes < 0) known = false; else sum += i.bytes;
        remove(to);
        remove(coming);
        if (!coming.mkdirs()) throw new IOException("no folder for it: " + coming);
        long room = coming.getUsableSpace();
        if (room < sum + spare) {
            problem = "There is not enough room: the copy needs " + (sum >> 20) + " MB and the import " + (spare >> 20) + " MB, and " + (room >> 20) + " MB are free.";
            remove(coming);
            return;
        }
        size = known ? sum : -1;
        boolean whole = false;
        try {
            for (Item i : all) {
                if (stop) return;
                i.to.getParentFile().mkdirs();
                long before = done;
                try (ParcelFileDescriptor p = getApplicationContext().getContentResolver().openFileDescriptor(DocumentsContract.buildDocumentUriUsingTree(tree, i.id), "r");
                     FileInputStream a = new FileInputStream(p.getFileDescriptor()); FileOutputStream b = new FileOutputStream(i.to)) {
                    LustreBytes.copy(a, b, i.bytes, coming, spare, STEPS);
                    if (!stop && p.canDetectErrors()) p.checkError();        // (a pipe whose other end broke off)
                }
                if (!stop && i.bytes >= 0 && done - before != i.bytes) throw new IOException(i.to.getName() + " could not be read to its end");
            }
            whole = !stop;
            if (whole && !coming.renameTo(to)) throw new IOException("the copy could not get its name");
            if (whole) path = to.getPath();
        } finally { if (path == null) remove(coming); }
    }
}
