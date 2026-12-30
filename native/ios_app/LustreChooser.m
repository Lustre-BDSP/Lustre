// The system's own file and folder chooser on an iPhone or iPad (PcIosChooser). What is chosen is read where it lies, without a copy: iOS gives the app the right to it
// until Lustre is closed, under its ordinary path; a bookmark gives it back after that (lustre_choose_keep, lustre_choose_kept). A single file that is only in iCloud is loaded first; a folder or
// the game's copy (gigabytes) that is not on the phone is refused, with words that say how to load it. All functions are called on the main thread, except those that say otherwise.
// Apple's rules for this: TN3150 (a file without its data is loaded by whoever opens or reads it, who waits for it: never on the main thread), "Providing access to directories" (bookmarks).
#import <Foundation/Foundation.h>
#import <UIKit/UIKit.h>
#import <UniformTypeIdentifiers/UniformTypeIdentifiers.h>
#include <errno.h>
#include <stdatomic.h>
#include <string.h>
#include <sys/resource.h>
#include <sys/stat.h>

extern UIViewController *UnityGetGLViewController(void);

@interface LustreChooser : NSObject <UIDocumentPickerDelegate>
@end

static LustreChooser *delegate;
static UIDocumentPickerViewController *shown;
static BOOL wasThere;                           // (it was on the screen: gone without an answer means that nothing was chosen)
static atomic_int finished;
static NSString *paths, *problem;
static NSURL *chosen;                           // (the last choice)
static NSFileCoordinator *loading;              // (for all files of a choice, while one may come from iCloud: once it is cancelled it begins no other either)
static int round_;                              // (which choice it is: an answer to one that was given up is not taken for the next one's)
static BOOL onlyHere;                           // (what is not on the phone is refused)
static CFAbsoluteTime opened, gone;             // (when it was opened; since when it is off the screen without an answer)

static void over(NSString *found, NSString *why) { paths = found; problem = why; atomic_store(&finished, 1); }

// ---- files without their data: iOS shows them like others, and whoever opens one waits until it is loaded, however long that takes, or gets an error after a while

static BOOL absent(NSString *path, BOOL *folder)
{
    struct stat s;
    if (lstat(path.fileSystemRepresentation, &s) != 0) return errno == EDEADLK;     // (a folder above it is not there itself)
    if (folder) *folder = S_ISDIR(s.st_mode);
    NSString *name = path.lastPathComponent;                                       // (older systems put ".name.icloud" in its place)
    return (s.st_flags & SF_DATALESS) != 0 || ([name hasPrefix:@"."] && [name hasSuffix:@".icloud"]);
}

/// How many files and folders at or below a path are not on the phone. Loads none of them. Not on the main thread: a game has 18,000 files.
static long missing(NSString *top)
{
    int before = getiopolicy_np(IOPOL_TYPE_VFS_MATERIALIZE_DATALESS_FILES, IOPOL_SCOPE_THREAD);
    setiopolicy_np(IOPOL_TYPE_VFS_MATERIALIZE_DATALESS_FILES, IOPOL_SCOPE_THREAD, IOPOL_MATERIALIZE_DATALESS_FILES_OFF);
    BOOL folder = NO;
    long count = absent(top, &folder) ? 1 : 0;
    if (!count && folder)
    {
        NSDirectoryEnumerator<NSString *> *all = [NSFileManager.defaultManager enumeratorAtPath:top];
        for (NSString *name in all)
            @autoreleasepool
            {
                BOOL inner = NO;
                if (!absent([top stringByAppendingPathComponent:name], &inner)) continue;
                count++;
                if (inner) [all skipDescendants];
            }
    }
    setiopolicy_np(IOPOL_TYPE_VFS_MATERIALIZE_DATALESS_FILES, IOPOL_SCOPE_THREAD, before < 0 ? IOPOL_MATERIALIZE_DATALESS_FILES_DEFAULT : before);
    return count;
}

static NSString *notHere(NSString *path)
{
    long n = missing(path);
    return n == 0 ? nil : [NSString stringWithFormat:@"%@ is not on this phone yet: %@ only in iCloud or with another service. Open the Files app, hold your finger on it, choose Download Now, and choose it here again once it is loaded.",
                           path.lastPathComponent, n == 1 ? @"it, or a part of it, is" : [NSString stringWithFormat:@"%ld of its files are", n]];
}

@implementation LustreChooser
- (void)documentPicker:(UIDocumentPickerViewController *)picker didPickDocumentsAtURLs:(NSArray<NSURL *> *)urls
{
    if (picker != shown) return;                // (given up before)
    shown = nil;
    chosen = urls.firstObject;
    // (NO does not mean that it cannot be read: a file in Lustre's own folder needs no right. Whether it can is found out by reading it.
    // The right to what is taken is not given back: a reader may still be at work on it. The right to what is refused or given up is)
    NSMutableArray<NSURL *> *rights = [NSMutableArray array];
    for (NSURL *url in urls) if ([url startAccessingSecurityScopedResource]) [rights addObject:url];
    int mine = round_;
    BOOL here = onlyHere;
    NSFileCoordinator *load = loading = [[NSFileCoordinator alloc] initWithFilePresenter:nil];
    dispatch_async(dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^{
        NSMutableArray<NSString *> *all = [NSMutableArray array], *whys = [NSMutableArray array];
        void (^giveBack)(NSURL *) = ^(NSURL *url) { if ([rights containsObject:url]) { [url stopAccessingSecurityScopedResource]; [rights removeObject:url]; } };
        for (NSURL *url in urls)
        {
            NSNumber *folder = nil;
            [url getResourceValue:&folder forKey:NSURLIsDirectoryKey error:nil];
            if (folder.boolValue || here)
            {
                NSString *not = notHere(url.path);
                if (not) { [whys addObject:not]; giveBack(url); } else [all addObject:url.path];
                continue;
            }
            NSError *wrong = nil;
            [load coordinateReadingItemAtURL:url options:0 error:&wrong byAccessor:^(NSURL *at) { [all addObject:at.path]; }];
            if (wrong) { [whys addObject:wrong.localizedDescription]; giveBack(url); }
        }
        dispatch_async(dispatch_get_main_queue(), ^{
            if (mine != round_) { for (NSURL *url in rights) [url stopAccessingSecurityScopedResource]; return; }
            loading = nil;
            // (of several files some can be taken and others not: both are told)
            over(all.count ? [all componentsJoinedByString:@"\n"] : nil, whys.count ? [whys componentsJoinedByString:@"\n"] : all.count ? nil : @"iOS gave no file.");
        });
    });
}
- (void)documentPickerWasCancelled:(UIDocumentPickerViewController *)picker { if (picker == shown) { shown = nil; over(nil, nil); } }
@end

/// what: 0 one file, 1 several files, 2 a folder, 3 one file that has to be on the phone. 0: the chooser could not be opened.
int lustre_choose(int what)
{
    UIViewController *under = UnityGetGLViewController();
    if (!under || under.presentedViewController) return 0;
    if (!delegate) delegate = [LustreChooser new];
    paths = problem = nil; loading = nil; wasThere = NO; onlyHere = what == 3; opened = CFAbsoluteTimeGetCurrent(); gone = 0; round_++; atomic_store(&finished, 0);
    shown = [[UIDocumentPickerViewController alloc] initForOpeningContentTypes:@[what == 2 ? UTTypeFolder : UTTypeItem] asCopy:NO];
    shown.allowsMultipleSelection = what == 1;
    shown.delegate = delegate;
    [under presentViewController:shown animated:YES completion:^{ wasThere = YES; }];
    return 1;
}

/// What is chosen is not wanted any more: a file that is still coming from iCloud is not waited for.
void lustre_choose_cancel(void)
{
    if (shown) { UIDocumentPickerViewController *it = shown; shown = nil; [it.presentingViewController dismissViewControllerAnimated:YES completion:nil]; }
    [loading cancel];
    loading = nil;
    round_++;
    over(nil, nil);
}

/// 1: it is over, and the two below say how.
int lustre_choose_done(void)
{
    if (!atomic_load(&finished) && shown && !shown.presentingViewController)
    {
        // (its answer can come a moment after it has left the screen; and one that never came onto it gives none)
        CFAbsoluteTime now = CFAbsoluteTimeGetCurrent();
        if (gone == 0) gone = now;
        if (wasThere ? now - gone > 2 : now - opened > 10) { shown = nil; round_++; over(nil, wasThere ? nil : @"iOS opened no file chooser."); }
    }
    else gone = 0;
    return atomic_load(&finished);
}

static char *text(NSString *s) { return s ? strdup(s.UTF8String) : NULL; }      // (C# frees it)
char *lustre_choose_paths(void) { return text(paths); }
char *lustre_choose_problem(void) { return text(problem); }

static NSString *keep(NSURL *url)
{
    return [[url bookmarkDataWithOptions:NSURLBookmarkCreationMinimalBookmark includingResourceValuesForKeys:nil relativeToURL:nil error:nil] base64EncodedStringWithOptions:0];
}

/// The last choice as a text that finds it again in a later run, or NULL.
char *lustre_choose_keep(void) { return text(keep(chosen)); }

/// Where the choice of an earlier run lies now, with the right to read it again; NULL: it is gone, or the right to it is. renewed: its new text when iOS says the old one is out of date, else NULL.
/// why: why it cannot be read although it was found, else NULL. Not on the main thread: iOS may have to ask for it.
char *lustre_choose_kept(const char *bookmark, char **renewed, char **why)
{
    *renewed = *why = NULL;
    @autoreleasepool
    {
        NSData *data = [[NSData alloc] initWithBase64EncodedString:@(bookmark) options:0];
        BOOL old = NO;
        NSURL *url = data ? [NSURL URLByResolvingBookmarkData:data options:0 relativeToURL:nil bookmarkDataIsStale:&old error:nil] : nil;
        if (!url) return NULL;
        BOOL right = [url startAccessingSecurityScopedResource];
        BOOL there = [url checkResourceIsReachableAndReturnError:nil];
        NSString *not = there ? notHere(url.path) : nil;
        if (there && old) *renewed = text(keep(url));
        if (right && (!there || not)) [url stopAccessingSecurityScopedResource];      // (it is not read)
        *why = text(not);
        return there ? text(url.path) : NULL;
    }
}

/// 0: from now on a file whose data is not on the phone is an error for whoever reads it, not a wait of minutes for each of thousands. 1: as iOS does it by itself.
void lustre_wait_for_files(int wait)
{
    setiopolicy_np(IOPOL_TYPE_VFS_MATERIALIZE_DATALESS_FILES, IOPOL_SCOPE_PROCESS, wait ? IOPOL_MATERIALIZE_DATALESS_FILES_DEFAULT : IOPOL_MATERIALIZE_DATALESS_FILES_OFF);
}
