
window.downloadHelper = (fileName, contentType, base64Data) => {
    const link = document.createElement('a');
    link.href = `data:${contentType};base64,${base64Data}`;
    link.download = fileName;
    link.click();
};

// Opens a PDF (base64) in a new browser tab using a Blob URL.
window.viewPdfHelper = (base64Data) => {
    const byteChars = atob(base64Data);
    const byteNumbers = new Array(byteChars.length);
    for (let i = 0; i < byteChars.length; i++) {
        byteNumbers[i] = byteChars.charCodeAt(i);
    }

    const byteArray = new Uint8Array(byteNumbers);
    const blob = new Blob([byteArray], { type: "application/pdf" });
    const blobUrl = URL.createObjectURL(blob);

    window.open(blobUrl, "_blank", "noopener,noreferrer");
};

// Prints a PDF (base64) through a hidden iframe so no popup window is needed
// (browsers block window.open after a Blazor Server round trip).
window.printPdfHelper = (base64Data) => {
    const byteChars = atob(base64Data);
    const byteArray = new Uint8Array(byteChars.length);
    for (let i = 0; i < byteChars.length; i++) {
        byteArray[i] = byteChars.charCodeAt(i);
    }

    const blobUrl = URL.createObjectURL(new Blob([byteArray], { type: "application/pdf" }));

    const frame = document.createElement("iframe");
    frame.style.cssText = "position:fixed;right:0;bottom:0;width:0;height:0;border:0;";
    frame.src = blobUrl;

    let printed = false;
    const doPrint = () => {
        if (printed) return;
        printed = true;
        try {
            frame.contentWindow.focus();
            frame.contentWindow.print();
        } catch (e) {
            // Fall back to the PDF viewer tab so the user can print from there.
            window.open(blobUrl, "_blank");
        }
        setTimeout(() => { frame.remove(); URL.revokeObjectURL(blobUrl); }, 60000);
    };

    frame.onload = () => setTimeout(doPrint, 500);
    document.body.appendChild(frame);
};

// Builds a receipt page whose paper size is set by the page itself, so the print window needs no manual
// choice of paper size or margins: "@page { size: <width>mm <height>mm; margin: 0 }".
// The font is sized so exactly "columns" characters fit across the roll.
window.buildReceiptHtml = (text, widthMm, columns, boldLines) => {
    const lines = text.replace(/\s+$/, "").split("\n");
    const sideMm = 2;
    const contentPx = (widthMm - 2 * sideMm) * 96 / 25.4;
    const fontPx = Math.floor(contentPx / (columns * 0.6) * 0.97 * 10) / 10;
    const lineMm = fontPx * 1.25 * 25.4 / 96;
    const heightMm = Math.ceil(lines.length * lineMm + 8);
    const bold = new Set(boldLines || []);
    const esc = (t) => t.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
    // Bold lines are wrapped in <b>; every line keeps its own row.
    const escaped = lines.map((l, i) => bold.has(i) ? "<b>" + esc(l) + "</b>" : esc(l)).join("\n");

    const html = '<!doctype html><html><head><meta charset="utf-8"><title>Receipt</title><style>' +
        "@page{size:" + widthMm + "mm " + heightMm + "mm;margin:0}" +
        "html,body{margin:0;padding:0;background:#fff}" +
        "pre{margin:0;padding:3mm " + sideMm + 'mm;font-family:"Courier New",monospace;font-size:' + fontPx + "px;line-height:1.25;white-space:pre;color:#000}" +
        "</style></head><body><pre>" + escaped + "</pre></body></html>";

    return { html: html, widthMm: widthMm, heightMm: heightMm, fontPx: fontPx };
};

// Prints the receipt text in a hidden frame, with the paper size already set.
window.printReceiptText = (text, widthMm, columns, boldLines) => {
    const page = window.buildReceiptHtml(text, widthMm, columns, boldLines);
    const frame = document.createElement("iframe");
    frame.style.cssText = "position:fixed;right:0;bottom:0;width:0;height:0;border:0;";
    frame.srcdoc = page.html;
    frame.onload = () => setTimeout(() => {
        try {
            frame.contentWindow.focus();
            frame.contentWindow.print();
        } catch (e) { /* the print window could not be opened */ }
        setTimeout(() => frame.remove(), 60000);
    }, 300);
    document.body.appendChild(frame);
};
