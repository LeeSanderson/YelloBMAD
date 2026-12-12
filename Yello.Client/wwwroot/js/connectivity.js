/*
    WHAT THE BROWSER KNOWS ABOUT THE CONNECTION AND THE TAB - for the sync channel.

    The channel cannot see that the tab was hidden, or that the browser went offline: these are document and window
    events. Each is passed on as it happens; nothing here polls or keeps time.
*/

export function observe(channel) {
    document.addEventListener('visibilitychange', () => {
        channel.invokeMethodAsync('Visibility', document.visibilityState === 'hidden');
    });

    window.addEventListener('online', () => channel.invokeMethodAsync('Online', true));
    window.addEventListener('offline', () => channel.invokeMethodAsync('Online', false));

    return document.visibilityState === 'hidden';
}
