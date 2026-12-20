// Print only the selected handover document, never the surrounding roster or notes.
export function printDocument(article) {
    const frame = document.createElement("iframe");
    frame.hidden = true;
    document.body.append(frame);
    try {
        const page = frame.contentDocument;
        page.documentElement.lang = document.documentElement.lang;
        page.body.append(page.importNode(article, true));
        frame.contentWindow.print();
    } finally {
        frame.remove();
    }
}
