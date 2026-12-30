package org.lustre.app;

import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;

/** A chosen document into a file of the app's, read from its start to its end: some apps that offer files give a pipe, in which no place can be looked up. For LustrePicker
 *  and LustreFolder. (Nothing of Android is used in here: tools/tests/test_android_app.py runs it on a computer.) */
final class LustreBytes {
    interface Steps { boolean stopped(); void copied(long bytes); }

    /** The bytes copied. size: how many it is said to have, -1 when nobody knows; in: the folder written to; spare: bytes that have to stay free there. */
    static long copy(InputStream from, OutputStream to, long size, File in, long spare, Steps steps) throws IOException {
        byte[] part = new byte[1 << 20];
        long all = 0;
        while (!steps.stopped()) {
            if (size < 0 && in.getUsableSpace() < spare + part.length) throw new IOException("there is not enough room on the phone");      // (a known size was compared with the room before)
            int n = from.read(part);
            if (n < 0) break;
            if (size >= 0 && all + n > size) throw new IOException("it is larger than it is said to be");
            to.write(part, 0, n);
            all += n;
            steps.copied(n);
        }
        return all;
    }
}
