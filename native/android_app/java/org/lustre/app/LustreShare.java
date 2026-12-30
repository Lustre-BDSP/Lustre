package org.lustre.app;

import android.app.Activity;
import android.content.ClipData;
import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.os.Environment;
import android.provider.MediaStore;
import android.widget.Toast;
import java.io.File;
import java.io.FileInputStream;
import java.io.IOException;
import java.io.OutputStream;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Date;
import java.util.List;
import java.util.Locale;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

/** "Share log" on the app's icon (hold it): the logs and the newest pictures as one file in Downloads, and Android's menu to send it. In a process of its
 *  own, so it also works when the game does not start. Neither saves nor the game file are in it. */
public class LustreShare extends Activity {
    static boolean busy;                                        // (the icon was held again while it is still at work)

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        if (busy) { finish(); return; }
        busy = true;
        // (not on the screen's thread: twenty large pictures take a while, and Android asks whether to close an app that does not answer)
        new Thread(() -> {
            String said;
            Intent send = null;
            try {
                List<File> files = files();
                if (files.isEmpty()) said = "There is no log yet: start Lustre once.";
                else {
                    String name = "Lustre-report-" + new SimpleDateFormat("yyyy-MM-dd-HHmmss", Locale.ROOT).format(new Date()) + ".zip";
                    Uri uri = save(name, files);
                    said = name + " is in Downloads.";
                    send = new Intent(Intent.ACTION_SEND).setType("application/zip").putExtra(Intent.EXTRA_STREAM, uri).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                    send.setClipData(ClipData.newRawUri(name, uri));
                    send = Intent.createChooser(send, name);
                }
            } catch (Exception e) { said = "The log could not be saved: " + e.getMessage(); }
            String words = said;
            Intent menu = send;
            runOnUiThread(() -> {
                busy = false;
                Toast.makeText(getApplicationContext(), words, Toast.LENGTH_LONG).show();
                try { if (menu != null && !isDestroyed()) startActivity(menu); }
                catch (RuntimeException e) { }                  // (no menu to send it with: it is in Downloads)
                finish();
            });
        }, "Lustre report").start();
    }

    List<File> files() {
        File from = LustreApp.folder(this);
        List<File> files = new ArrayList<>();
        for (String n : new String[] { "Lustre-log.txt", "Lustre-log-before.txt", "Lustre-memory.txt", "Lustre-converting.txt", "Lustre-crash-before.bin", "settings.ini" }) { File f = new File(from, n); if (f.isFile()) files.add(f); }
        File[] shots = new File(from, "screenshots").listFiles(File::isFile);
        if (shots != null) { Arrays.sort(shots, (a, b) -> Long.compare(b.lastModified(), a.lastModified())); files.addAll(Arrays.asList(shots).subList(0, Math.min(20, shots.length))); }
        return files;
    }

    /** The files as one in Downloads. It is seen there only once it is whole, and nothing stays of one that could not be written. */
    Uri save(String name, List<File> files) throws IOException {
        ContentResolver r = getContentResolver();
        ContentValues v = new ContentValues();
        v.put(MediaStore.MediaColumns.DISPLAY_NAME, name); v.put(MediaStore.MediaColumns.MIME_TYPE, "application/zip"); v.put(MediaStore.MediaColumns.RELATIVE_PATH, Environment.DIRECTORY_DOWNLOADS);
        v.put(MediaStore.MediaColumns.IS_PENDING, 1);
        Uri uri = r.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, v);
        if (uri == null) throw new IOException("Android made no file in Downloads");
        boolean whole = false;
        try {
            try (OutputStream o = r.openOutputStream(uri); ZipOutputStream z = new ZipOutputStream(o)) {
                byte[] b = new byte[65536];
                for (File f : files) {
                    ZipEntry e = new ZipEntry(f.getName());
                    e.setTime(f.lastModified());                // (which run it is from)
                    z.putNextEntry(e);
                    try (FileInputStream i = new FileInputStream(f)) { for (int n; (n = i.read(b)) > 0; ) z.write(b, 0, n); }
                    z.closeEntry();
                }
            }
            ContentValues done = new ContentValues();
            done.put(MediaStore.MediaColumns.IS_PENDING, 0);
            r.update(uri, done, null, null);
            whole = true;
        } finally { if (!whole) r.delete(uri, null, null); }
        return uri;
    }
}
