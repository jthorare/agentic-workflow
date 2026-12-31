#import <Cocoa/Cocoa.h>
#import <WebKit/WebKit.h>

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
