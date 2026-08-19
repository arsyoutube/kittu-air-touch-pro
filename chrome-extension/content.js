// Content script for in-browser tab controls
console.log('AirTouch Content Controller active on page.');

// Listen for remote DOM commands if needed
window.addEventListener('message', (event) => {
    if (event.data && event.data.source === 'AIRTOUCH_REMOTE') {
        const { action, payload } = event.data;
        if (action === 'SCROLL') {
            window.scrollBy({ top: payload.deltaY, behavior: 'smooth' });
        }
    }
});
