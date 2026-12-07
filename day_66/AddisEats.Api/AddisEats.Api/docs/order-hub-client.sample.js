// Addis Eats — reference client for the live order status hub (/hubs/orders).
//
// This module is committed as documentation: the Module 3 frontend adapts it
// (or copies the wiring) into its own service layer. It demonstrates the four
// required behaviours:
//   1. accessTokenFactory — the hub authenticates from the access_token query
//      string, which the SignalR client sends automatically on WebSocket and
//      negotiate requests; no headers or cookies are involved.
//   2. withAutomaticReconnect — reconnects forever: fast at first, then every
//      30 seconds.
//   3. group re-join — server-side group membership does not survive a
//      reconnect, so every watched order is re-invoked on `onreconnected`.
//   4. HTTP refetch — the socket carries only status deltas; the authoritative
//      order state is refetched over authorized HTTP after reconnecting (and
//      after each delta and initial join, so nothing important reaches the
//      client only over the socket).
//
// Install the SignalR client next to the app code: `npm i @microsoft/signalr`.

import * as signalR from "@microsoft/signalr";

const reconnectDelaysMs = [0, 2000, 5000, 10000];

const infiniteRetryPolicy = {
  nextRetryDelayInMilliseconds(retryContext) {
    const { previousRetryCount } = retryContext;
    if (previousRetryCount < reconnectDelaysMs.length) {
      return reconnectDelaysMs[previousRetryCount];
    }
    return 30000; // keep trying every 30 s
  }
};

/**
 * Creates the order hub connection and returns a small watch API.
 *
 * @param {object} options
 * @param {string} options.baseUrl            API origin, for example "http://localhost:5179".
 * @param {() => string} options.getAccessToken  Returns the current access token (called per request/reconnect).
 * @param {(update: {orderId: number, status: string, changedAtUtc: string}) => void} options.onOrderStatusChanged
 * @param {(orderId: number) => Promise<void>} options.refetchOrder  Authorized HTTP GET /api/v1/orders/{id} + state update.
 */
export function createOrderHubConnection({
  baseUrl,
  getAccessToken,
  onOrderStatusChanged,
  refetchOrder
}) {
  const watchedOrderIds = new Set();     // groups currently (or last) joined
  const pendingWatchOrderIds = new Set(); // joins requested while disconnected
  let startingPromise = null;

  const connection = new signalR.HubConnectionBuilder()
    .withUrl(`${baseUrl}/hubs/orders`, {
      accessTokenFactory: () => getAccessToken()
    })
    .withAutomaticReconnect(infiniteRetryPolicy)
    .configureLogging(signalR.LogLevel.Information)
    .build();

  // Delta only: { orderId, status, changedAtUtc }. Treat it as a hint and
  // refetch over HTTP — the socket never carries the order record.
  connection.on("OrderStatusChanged", update => {
    if (!update || typeof update.orderId !== "number") return;
    onOrderStatusChanged(update);
    void refetchOrder(update.orderId);
  });

  connection.onreconnected(async () => {
    // 1. Re-join every group: server-side membership does not survive a
    //    reconnect. 2. Refetch over HTTP: events raised while offline are not
    //    replayed by the server.
    for (const orderId of [...watchedOrderIds, ...pendingWatchOrderIds]) {
      await invokeWatch(orderId);
    }
    for (const orderId of watchedOrderIds) {
      await refetchOrder(orderId);
    }
  });

  async function invokeWatch(orderId) {
    try {
      await connection.invoke("WatchOrder", orderId); // HubException surfaces here on refusal
      watchedOrderIds.add(orderId);
      pendingWatchOrderIds.delete(orderId);
    } catch (error) {
      // Keep the join pending for the next (re)connect; rethrow for caller UI.
      pendingWatchOrderIds.add(orderId);
      throw error;
    }
  }

  async function flushPendingJoins() {
    for (const orderId of [...pendingWatchOrderIds]) {
      await invokeWatch(orderId);
    }
  }

  async function ensureConnected() {
    if (connection.state === signalR.HubConnectionState.Disconnected) {
      startingPromise = startingPromise ?? connection.start().then(async () => {
        // The initial connect does not raise `onreconnected` — flush joins now.
        await flushPendingJoins();
      }).finally(() => {
        startingPromise = null;
      });
      await startingPromise;
    }
  }

  async function watchOrder(orderId) {
    if (watchedOrderIds.has(orderId)) return;
    pendingWatchOrderIds.add(orderId);
    await ensureConnected();
    await flushPendingJoins();
    // Refetch once over HTTP so the UI starts from authoritative state.
    await refetchOrder(orderId);
  }

  async function unwatchOrder(orderId) {
    watchedOrderIds.delete(orderId);
    pendingWatchOrderIds.delete(orderId);
    if (connection.state === signalR.HubConnectionState.Connected) {
      await connection.invoke("UnwatchOrder", orderId);
    }
  }

  async function stop() {
    await connection.stop();
  }

  return { watchOrder, unwatchOrder, stop, connection };
}
