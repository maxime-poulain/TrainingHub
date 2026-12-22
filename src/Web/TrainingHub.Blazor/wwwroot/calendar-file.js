// Hand a calendar file the page already holds to the browser's own download.
export async function saveCalendar(name, stream) {
    const file = new Blob([await stream.arrayBuffer()], { type: "text/calendar;charset=utf-8" });
    const address = URL.createObjectURL(file);
    try {
        const link = document.createElement("a");
        link.href = address;
        link.download = name;
        link.click();
    } finally {
        URL.revokeObjectURL(address);
    }
}
