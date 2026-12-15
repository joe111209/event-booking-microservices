const API_BASE = import.meta.env.VITE_BOOKING_API_URL || "http://localhost:8080";
const WS_BASE = import.meta.env.VITE_BOOKING_WS_URL || "ws://localhost:8080";

export async function fetchBookings(token) {
  const res = await fetch(`${API_BASE}/api/bookings`, {
    headers: { Authorization: `Bearer ${token}` }
  });
  if (!res.ok) throw new Error(`Failed to load bookings (${res.status})`);
  return res.json();
}

export async function createBooking(token, payload) {
  const res = await fetch(`${API_BASE}/api/bookings`, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      Authorization: `Bearer ${token}`
    },
    body: JSON.stringify(payload)
  });
  const body = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error(body.error || `Create failed (${res.status})`);
  return body;
}

export async function updateBooking(token, id, payload) {
  const res = await fetch(`${API_BASE}/api/bookings/${encodeURIComponent(id)}`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
      Authorization: `Bearer ${token}`
    },
    body: JSON.stringify(payload)
  });
  const body = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error(body.error || `Update failed (${res.status})`);
  return body;
}

export async function cancelBooking(token, id) {
  const res = await fetch(`${API_BASE}/api/bookings/${encodeURIComponent(id)}`, {
    method: "DELETE",
    headers: { Authorization: `Bearer ${token}` }
  });
  const body = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error(body.error || `Cancel failed (${res.status})`);
  return body;
}

export function subscribeToResource(token, resourceId, onEvent, onStatus) {
  const wsUrl = `${WS_BASE}/ws/bookings?access_token=${encodeURIComponent(token)}`;
  const ws = new WebSocket(wsUrl);

  ws.onopen = () => {
    ws.send(JSON.stringify({ action: "subscribe", resourceId }));
  };

  ws.onmessage = (event) => {
    const data = JSON.parse(event.data);
    if (data.status === "subscribed" || data.status === "error") {
      onStatus?.(data);
    } else {
      onEvent?.(data);
    }
  };

  return () => ws.close();
}
