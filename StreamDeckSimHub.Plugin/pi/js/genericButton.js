// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

const genericButtonAction = 'net.planetrenner.simhub.generic-button';

$PI.onConnected(async jsn => {
    updateNameField(jsn.actionInfo.payload.settings);
});

$PI.onDidReceiveSettings(genericButtonAction, async jsn => {
    updateNameField(jsn.payload.settings);
});

$PI.onSendToPropertyInspector(genericButtonAction, jsn => {
    const result = jsn.payload;
    if (result?.message === 'clipboardResult') {
        // Result of either "Copy to Clipboard" or "Paste from Clipboard"
        showClipboardStatus(result.status);
        if (typeof result.name === 'string') {
            updateNameField(result);
        }
    }
});

function updateNameField(settings) {
    if ('name' in settings) {
        document.getElementById('name').value = settings.name;
    }
}

function showClipboardStatus(status) {
    document.getElementById('clipboard-status-row').classList.toggle('hidden', !status);
    document.getElementById('clipboard-status').textContent = status;
}

const openEditor = () => {
    $PI.sendToPlugin({Event: 'openEditor'});
}

const transferSettings = (event) => {
    showClipboardStatus('');
    $PI.sendToPlugin({Event: event});
}
