"use strict";

for (const form of document.querySelectorAll("form[data-confirm]")) {
    form.addEventListener("submit", event => {
        if (!window.confirm(form.dataset.confirm)) {
            event.preventDefault();
        }
    });
}

const addRange = document.getElementById("add-weekly-time");
if (addRange) {
    const start = document.getElementById("custom-start");
    const end = document.getElementById("custom-end");
    const times = document.getElementById("weekly-times");
    const message = document.getElementById("weekly-time-message");

    addRange.addEventListener("click", () => {
        if (!start.value || !end.value || start.value >= end.value) {
            message.textContent = "Enter an end time after the start time.";
            start.focus();
            return;
        }
        const range = `${start.value}–${end.value}`;
        const existing = Array.from(times.querySelectorAll("input")).find(input => input.value === range);
        if (existing) {
            existing.checked = true;
        } else {
            const label = document.createElement("label");
            label.className = "check";
            const checkbox = document.createElement("input");
            checkbox.type = "checkbox";
            checkbox.name = "Times";
            checkbox.value = range;
            checkbox.checked = true;
            label.append(checkbox, document.createTextNode(range));
            times.append(label);
        }
        message.textContent = `Selected ${range}.`;
        start.value = "";
        end.value = "";
        start.focus();
    });
}

const bookingFilters = document.getElementById("booking-filters");
if (bookingFilters) {
    const bookingForm = document.getElementById("booking-form");
    let filterRequest;

    bookingFilters.addEventListener("change", (event) => {
        if (!event.target.matches("[data-slot-filter]")) return;
        if (event.target.dataset.slotFilter === "specialty") bookingFilters.elements.doctorId.value = "";
        bookingFilters.requestSubmit();
    });

    bookingFilters.addEventListener("submit", async (event) => {
        event.preventDefault();
        filterRequest?.abort();
        const request = new AbortController();
        filterRequest = request;
        const url = new URL(bookingFilters.action);
        url.search = new URLSearchParams(new FormData(bookingFilters)).toString();
        bookingForm.querySelectorAll('button[type="submit"]').forEach(button => button.disabled = true);

        try {
            const response = await fetch(url, { signal: request.signal });
            if (!response.ok || response.redirected) throw new Error("Unable to load slots");
            const page = new DOMParser().parseFromString(await response.text(), "text/html");
            const doctors = page.getElementById("doctor");
            const slots = page.getElementById("booking-slots");
            if (!doctors || !slots) throw new Error("Unable to load slots");
            document.getElementById("doctor").replaceChildren(...doctors.childNodes);
            document.getElementById("booking-slots").replaceWith(slots);
        } catch (error) {
            if (error.name === "AbortError") return;
            if (filterRequest !== request) return;
            const slots = document.getElementById("booking-slots");
            slots.textContent = "Unable to refresh slots. Select Show slots to retry.";
            return;
        }
        if (filterRequest === request) {
            bookingForm.querySelectorAll('button[type="submit"]').forEach(button => button.disabled = false);
        }
    });
}

const bookingDetails = document.querySelector("[data-booking-details]");
if (bookingDetails?.dataset.statusUrl) {
    const pollBooking = async () => {
        try {
            const response = await fetch(bookingDetails.dataset.statusUrl, { cache: "no-store" });
            if (response.redirected || [401, 403, 404].includes(response.status)) return;

            if (response.ok && response.status !== 204) {
                const html = await response.text();
                const page = new DOMParser().parseFromString(html, "text/html");
                const updatedDetails = page.querySelector("[data-booking-details]");
                if (updatedDetails) {
                    updatedDetails.classList.add("booking-progress-updated");
                    bookingDetails.replaceWith(updatedDetails);
                    return;
                }
            }
        } catch {
            // Keep the current status while a temporary connection problem clears.
        }

        if (bookingDetails.isConnected) window.setTimeout(pollBooking, 3000);
    };

    window.setTimeout(pollBooking, 3000);
}
