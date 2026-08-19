// Background service worker for AirTouch Chrome Extension
chrome.runtime.onInstalled.addListener(() => {
    console.log('AirTouch Remote Extension installed successfully.');
});

// Listen for messages from popup or content script
chrome.runtime.onMessage.addListener((request, sender, sendResponse) => {
    if (request.type === 'GET_TAB_INFO') {
        chrome.tabs.query({ active: true, currentWindow: true }, (tabs) => {
            sendResponse({ activeTab: tabs[0] });
        });
        return true;
    }
});
