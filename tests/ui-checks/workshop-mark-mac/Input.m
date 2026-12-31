#import <Cocoa/Cocoa.h>
#import <ScreenCaptureKit/ScreenCaptureKit.h>
#import <WebKit/WebKit.h>
#include <stdatomic.h>

// All events target the center of the 400 x 400 page in the owner's upper left.
static NSPoint point(NSWindow *owner, NSWindow *window) {
    NSPoint center = NSMakePoint(200, owner.contentView.bounds.size.height - 200);
    return [window convertPointFromScreen:[owner convertPointToScreen:center]];
}

NSWindow *Owner(id handle) {
    return [handle isKindOfClass:NSWindow.class] ? handle : [handle window];
}

// Ask the window server what is on top. Never fall back to a guessed target or
// send events to a different app if another window obscures the test.
NSWindow *Target(NSWindow *owner) {
    NSPoint center = point(owner, owner);
    NSView *page = [owner.contentView hitTest:center];
    if (![page isKindOfClass:WKWebView.class]) return nil;
    NSInteger top = [NSWindow windowNumberAtPoint:[owner convertPointToScreen:center]
                     belowWindowWithWindowNumber:0];
    NSWindow *window = [NSApp windowWithWindowNumber:top];
    if (!window.visible || window.ignoresMouseEvents) return nil;
    return [window.contentView hitTest:point(owner, window)] ? window : nil;
}

// The four red edge midpoints and a point just outside the left edge must all
// have this window immediately above the actual WKWebView.
static const NSPoint samples[] = {{81, 200}, {318, 200}, {200, 81}, {200, 318}, {72, 200}};
int AbovePage(NSWindow *owner, NSWindow *overlay) {
    if (!overlay.visible || overlay.alphaValue < 0.99 || overlay.opaque ||
        !(overlay.occlusionState & NSWindowOcclusionStateVisible)) return 0;
    for (int i = 0; i < 5; i++) {
        NSPoint p = NSMakePoint(samples[i].x, owner.contentView.bounds.size.height - samples[i].y);
        if (![[owner.contentView hitTest:p] isKindOfClass:WKWebView.class]) return 0;
        NSPoint screen = [owner convertPointToScreen:p];
        if ([NSWindow windowNumberAtPoint:screen belowWindowWithWindowNumber:0] != overlay.windowNumber ||
            [NSWindow windowNumberAtPoint:screen belowWindowWithWindowNumber:overlay.windowNumber] != owner.windowNumber) return 0;
    }
    return 1;
}

static BOOL hasPage(NSBitmapImageRep *image, BOOL marking) {
    for (int i = 0; marking && i < 4; i++) {
        NSColor *c = [[image colorAtX:samples[i].x y:samples[i].y] colorUsingColorSpace:NSColorSpace.sRGBColorSpace];
        if (c.alphaComponent < 0.8 || c.redComponent < MAX(c.greenComponent, c.blueComponent) + 0.25) return NO;
    }
    NSColor *page = [[image colorAtX:72 y:200] colorUsingColorSpace:NSColorSpace.sRGBColorSpace];
    NSColor *control = [[image colorAtX:100 y:200] colorUsingColorSpace:NSColorSpace.sRGBColorSpace];
    return MIN(page.redComponent, MIN(page.greenComponent, page.blueComponent)) > 0.7 &&
        control.blueComponent > control.redComponent + 0.1;
}

// One outstanding capture. Never enumerate general shareable content, capture
// the display unfiltered, or request permission if either test window is absent.
static atomic_int result;
int CaptureResult(void) { return result; }
void Capture(NSWindow *owner, NSWindow *overlay) {
    result = 0;
    if (@available(macOS 14.4, *)) {
        NSInteger pageID = owner.windowNumber, overlayID = overlay.windowNumber;
        CGDirectDisplayID displayID = [owner.screen.deviceDescription[@"NSScreenNumber"] unsignedIntValue];
        NSRect area = [owner convertRectToScreen:NSMakeRect(0, owner.contentView.bounds.size.height - 400, 400, 400)];
        NSRect screen = owner.screen.frame;
        CGRect crop = CGRectMake(NSMinX(area) - NSMinX(screen), NSMaxY(screen) - NSMaxY(area), 400, 400);
        [SCShareableContent getCurrentProcessShareableContentWithCompletionHandler:^(SCShareableContent *content, NSError *error) {
            SCWindow *page = nil, *mark = nil;
            SCDisplay *display = nil;
            for (SCWindow *w in content.windows) {
                if (w.windowID == pageID) page = w;
                if (w.windowID == overlayID) mark = w;
            }
            for (SCDisplay *d in content.displays) if (d.displayID == displayID) display = d;
            if (!page || (overlayID && !mark) || !display) { result = -1; return; }
            NSArray *windows = overlayID ? @[page, mark] : @[page];
            SCContentFilter *filter = [[SCContentFilter alloc] initWithDisplay:display includingWindows:windows];
            SCStreamConfiguration *config = [SCStreamConfiguration new];
            config.showsCursor = NO;
            config.includeChildWindows = NO;
            config.sourceRect = crop;
            config.width = 400;
            config.height = 400;
            [SCScreenshotManager captureImageWithFilter:filter configuration:config completionHandler:^(CGImageRef frame, NSError *failure) {
                if (!frame) { NSLog(@"No test-window capture: %@", failure); result = -1; return; }
                NSBitmapImageRep *image = [[NSBitmapImageRep alloc] initWithCGImage:frame];
                if (getenv("CTXUX_OUT")) {
                    NSString *name = overlayID ? @"overlay.png" : @"page.png";
                    [[image representationUsingType:NSBitmapImageFileTypePNG properties:@{}] writeToFile:name atomically:YES];
                }
                result = hasPage(image, overlayID != 0) ? 1 : 2;
            }];
        }];
    } else {
        result = -1;
    }
}

static NSEvent *mouse(NSWindow *owner, NSWindow *window, NSEventType type) {
    return [NSEvent mouseEventWithType:type location:point(owner, window) modifierFlags:0
        timestamp:NSProcessInfo.processInfo.systemUptime windowNumber:window.windowNumber
        context:nil eventNumber:1 clickCount:1 pressure:1];
}

// Synthetic motion doesn't run AppKit's physical tracking loop. Deliver it to
// the active tracking area that the actual view registered at this point.
int Hover(NSWindow *owner, NSWindow *window) {
    NSPoint p = point(owner, window);
    NSView *hit = [window.contentView hitTest:p];
    for (NSTrackingArea *area in hit.trackingAreas) {
        if (!(area.options & NSTrackingMouseMoved) || !(area.options & NSTrackingActiveAlways)) continue;
        [hit mouseEntered:[NSEvent enterExitEventWithType:NSEventTypeMouseEntered location:p modifierFlags:0
            timestamp:NSProcessInfo.processInfo.systemUptime windowNumber:window.windowNumber
            context:nil eventNumber:0 trackingNumber:0 userData:nil]];
        [(NSResponder *)area.owner mouseMoved:mouse(owner, window, NSEventTypeMouseMoved)];
        return 1;
    }
    return 0;
}

void Click(NSWindow *owner, NSWindow *window) {
    [window sendEvent:mouse(owner, window, NSEventTypeLeftMouseDown)];
    [window sendEvent:mouse(owner, window, NSEventTypeLeftMouseUp)];
}

void Escape(NSWindow *owner) {
    NSWindow *window = NSApp.keyWindow ?: owner;
    for (NSEventType type = NSEventTypeKeyDown; type <= NSEventTypeKeyUp; type++) {
        [window sendEvent:[NSEvent keyEventWithType:type location:NSZeroPoint modifierFlags:0
            timestamp:NSProcessInfo.processInfo.systemUptime windowNumber:window.windowNumber
            context:nil characters:@"\033" charactersIgnoringModifiers:@"\033" isARepeat:NO keyCode:53]];
    }
}
