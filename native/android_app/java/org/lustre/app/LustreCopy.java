package org.lustre.app;

import android.app.Activity;
import android.content.ContentResolver;
import android.content.Context;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Bundle;
import android.os.ParcelFileDescriptor;
import android.provider.DocumentsContract;
import android.provider.DocumentsContract.Document;
import android.system.ErrnoException;
import android.system.Os;
import android.system.OsConstants;
import java.io.FileNotFoundException;
import java.io.IOException;
import java.util.ArrayList;

/** The player's own copy of the game, chosen with Android's folder or file chooser and read where it lies: no second copy, and no permission for all files. Android gives
 *  such files no path the app could open, only descriptors; PcChosenCopy reads through those. The right to read the choice is kept, so that a conversion goes on after the
 *  app was ended. One choice at a time; PcChosenCopy looks at the fields below. */
public class LustreCopy extends Activity {
    public static volatile boolean busy;
    public static volatile String chosen, name, files, problem;     // the choice (a content:// address) and its name; its files, "bytes TAB id TAB path" a line; why there is none
    static volatile Context app;
    static volatile Uri at;
    static volatile int look;                                       // (an older look that is still at work says nothing any more)
    static boolean one;
    static final int DEEP = 3;

    /** file: one file is chosen (a .nup), not a folder. */
    public static boolean open(Activity from, boolean file) {
        if (busy) return false;
        begin(from); one = file;
        try { from.startActivity(new Intent(from, LustreCopy.class)); }
        catch (RuntimeException e) { problem = "Android opened no chooser: " + e.getMessage(); busy = false; return false; }
        return true;
    }

    /** The choice of an earlier run. */
    public static void again(Activity from, String before) {
        if (busy) return;
        begin(from);
        read(Uri.parse(before));
    }

    /** The descriptor of a file by its id, which is the caller's to close. */
    public static int descriptor(String id) throws IOException { return open(at, id).detachFd(); }

    /** PcChosenCopy reads at any place of a file. Some apps that offer files give a pipe, where that cannot be done. */
    static ParcelFileDescriptor open(Uri from, String id) throws IOException {
        ParcelFileDescriptor p = app.getContentResolver().openFileDescriptor(DocumentsContract.isTreeUri(from) ? DocumentsContract.buildDocumentUriUsingTree(from, id) : from, "r");
        if (p == null) throw new FileNotFoundException(id);
        try { Os.lseek(p.getFileDescriptor(), 0, OsConstants.SEEK_CUR); return p; }
        catch (ErrnoException e) { p.close(); throw new IOException("the app that offers it does not let Lustre read it in place. Copy it into the phone's own storage and choose it there."); }
    }

    static void begin(Context from) { busy = true; chosen = name = files = problem = null; app = from.getApplicationContext(); look++; }

    boolean asked;

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        if (state != null || !busy || asked) { if (!busy) finish(); return; }
        asked = true;
        Intent i = new Intent(one ? Intent.ACTION_OPEN_DOCUMENT : Intent.ACTION_OPEN_DOCUMENT_TREE);
        if (one) i.addCategory(Intent.CATEGORY_OPENABLE).setType("*/*");
        i.putExtra(Intent.EXTRA_LOCAL_ONLY, true).putExtra(DocumentsContract.EXTRA_INITIAL_URI, DocumentsContract.buildDocumentUri("com.android.externalstorage.documents", "primary:Download"));
        try { startActivityForResult(i, 1); }
        catch (RuntimeException e) { problem = "This phone has no such chooser."; busy = false; finish(); }
    }

    @Override protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        Uri uri = result == RESULT_OK && data != null ? data.getData() : null;
        if (uri == null) busy = false;
        else {
            try { keep(uri); } catch (RuntimeException e) { }       // (then it holds until the app ends)
            read(uri);
        }
        finish();
    }

    static void keep(Uri uri) {
        ContentResolver r = app.getContentResolver();
        r.takePersistableUriPermission(uri, Intent.FLAG_GRANT_READ_URI_PERMISSION);
        // (only this one is needed: the rights to earlier choices are given back)
        for (android.content.UriPermission p : r.getPersistedUriPermissions())
            if (!p.getUri().equals(uri)) r.releasePersistableUriPermission(p.getUri(), Intent.FLAG_GRANT_READ_URI_PERMISSION);
    }

    static void read(Uri uri) {
        int mine = look;
        new Thread(() -> {
            String called = null, found = null, wrong = null;
            try {
                StringBuilder all = new StringBuilder();
                if (DocumentsContract.isTreeUri(uri)) {
                    String top = DocumentsContract.getTreeDocumentId(uri);
                    called = top.substring(Math.max(top.lastIndexOf('/'), top.lastIndexOf(':')) + 1);
                    look(uri, top, DEEP, all);
                } else {
                    Entry e = rows(uri).get(0);
                    called = e.name;
                    line(all, uri, e, e.name);
                }
                found = all.toString();
            } catch (IOException | RuntimeException e) { wrong = String.valueOf(e.getMessage()); }     // (gone, or the right to it is)
            if (mine != look) return;
            at = uri; name = called; files = found; problem = wrong; chosen = uri.toString(); busy = false;
        }, "Lustre looks at the copy").start();
    }

    static final class Entry { String id, name; boolean folder; long bytes; }

    static ArrayList<Entry> rows(Uri of) {
        ArrayList<Entry> all = new ArrayList<>();
        try (Cursor c = app.getContentResolver().query(of, new String[] { Document.COLUMN_DOCUMENT_ID, Document.COLUMN_DISPLAY_NAME, Document.COLUMN_MIME_TYPE, Document.COLUMN_SIZE }, null, null, null)) {
            if (c == null) throw new IllegalStateException("nothing is known about " + of);
            while (c.moveToNext()) {
                Entry e = new Entry();
                e.id = c.getString(0); e.name = c.getString(1); e.folder = Document.MIME_TYPE_DIR.equals(c.getString(2)); e.bytes = c.isNull(3) ? -1 : c.getLong(3);
                if (e.name != null && !e.name.isEmpty() && !e.name.startsWith(".") && e.name.indexOf('/') < 0 && e.name.indexOf('\n') < 0) all.add(e);
            }
        }
        if (all.isEmpty() && !DocumentsContract.isTreeUri(of)) throw new IllegalStateException("it is not there");
        return all;
    }

    static ArrayList<Entry> in(Uri tree, String id) { return rows(DocumentsContract.buildChildDocumentsUriUsingTree(tree, id)); }

    static void line(StringBuilder to, Uri from, Entry e, String path) throws IOException {
        // (the first file is opened: whether what this app offers can be read is said now, not in the middle of a conversion. So is one whose size Android does not know)
        long bytes = e.bytes;
        if (bytes < 0 || to.length() == 0) try (ParcelFileDescriptor p = open(from, e.id)) { if (bytes < 0) bytes = p.getStatSize(); }
        if (bytes < 0) throw new IOException("the size of " + e.name + " is not known.");
        to.append(bytes).append('\t').append(e.id).append('\t').append(path).append('\n');
    }

    /** The first folder that holds a game's two folders (or the data of one), or a .nup file: only that much is listed, whatever else lies in the chosen one. */
    static boolean look(Uri tree, String id, int deep, StringBuilder to) throws IOException {
        ArrayList<Entry> here = in(tree, id);
        boolean game = false;
        for (Entry e : here) game |= e.folder && (e.name.equalsIgnoreCase("romfs") || e.name.equals("Data"));
        if (game) {
            for (Entry e : here) if (e.folder && (e.name.equalsIgnoreCase("romfs") || e.name.equalsIgnoreCase("exefs") || e.name.equals("Data"))) take(tree, e, e.name, to);
            return true;
        }
        for (Entry e : here) if (!e.folder && e.name.toLowerCase(java.util.Locale.ROOT).endsWith(".nup")) { line(to, tree, e, e.name); return true; }
        if (deep > 0) for (Entry e : here) if (e.folder && look(tree, e.id, deep - 1, to)) return true;
        return false;
    }

    static void take(Uri tree, Entry e, String path, StringBuilder to) throws IOException {
        if (!e.folder) { line(to, tree, e, path); return; }
        for (Entry f : in(tree, e.id)) take(tree, f, path + "/" + f.name, to);
    }
}
