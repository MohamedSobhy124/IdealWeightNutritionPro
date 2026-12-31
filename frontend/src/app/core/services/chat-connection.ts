import { signal } from '@angular/core';
import type * as SignalR from '@microsoft/signalr';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService } from './auth.service';

const RETRY_MS = 15_000;

/** The hub lives next to the API, which on the live site is on another address than the shop. */
export function chatHubUrl(apiBaseUrl: string): string {
  return hubUrl(apiBaseUrl, 'chat');
}

export function hubUrl(apiBaseUrl: string, hub: 'chat' | 'notifications'): string {
  return `${apiBaseUrl.replace(/\/api\/?$/, '')}/hubs/${hub}`;
}

/**
 * One live connection to the chat hub. It joins after every (new) connection, and keeps trying for as
 * long as it is wanted. Messages are never sent through it, so without it the chat only gets slower.
 */
export class ChatConnection {
  private connection: SignalR.HubConnection | null = null;
  private wanted = false;
  private run = 0;
  private retry: ReturnType<typeof setTimeout> | undefined;
  private readonly liveSignal = signal(false);
  /** Connected and joined. */
  readonly live = this.liveSignal.asReadonly();

  constructor(
    private readonly auth: AuthService,
    private readonly join: (connection: SignalR.HubConnection) => Promise<boolean>,
    private readonly handlers: Record<string, (...args: never[]) => void>,
    /** After every join: fetch what was missed. */
    private readonly joined: () => void,
  ) {}

  start(): void {
    if (this.wanted) return;
    this.wanted = true;
    void this.open(++this.run);
  }

  stop(): void {
    this.wanted = false;
    this.run++;
    clearTimeout(this.retry);
    this.liveSignal.set(false);
    const connection = this.connection;
    this.connection = null;
    void connection?.stop().catch(() => undefined);
  }

  /** Says something small to the other side; nothing depends on its arrival. */
  tell(method: string, ...args: unknown[]): void {
    if (this.live()) this.connection?.send(method, ...args).catch(() => undefined);
  }

  private async open(run: number): Promise<void> {
    try {
      const signalR = await import('@microsoft/signalr');
      if (run !== this.run) return;
      const connection = new signalR.HubConnectionBuilder()
        .withUrl(chatHubUrl(environment.apiBaseUrl), {
          accessTokenFactory: () => this.token(),
          withCredentials: false,
        })
        .withAutomaticReconnect([0, 2000, 5000, 10_000, 30_000])
        .configureLogging(signalR.LogLevel.None)
        .build();
      this.connection = connection;
      for (const [name, handler] of Object.entries(this.handlers)) {
        connection.on(name, (...args: unknown[]) => run === this.run && handler(...(args as never[])));
      }
      connection.onreconnecting(() => run === this.run && this.liveSignal.set(false));
      connection.onreconnected(() => void this.enter(connection, run));
      connection.onclose(() => this.again(run));
      await connection.start();
      await this.enter(connection, run);
    } catch {
      this.again(run);
    }
  }

  private async enter(connection: SignalR.HubConnection, run: number): Promise<void> {
    const joined = await this.join(connection).catch(() => false);
    if (run !== this.run) return;
    if (joined) {
      this.liveSignal.set(true);
      this.joined();
    } else {
      // Closing it leads to a new try with a renewed sign-in.
      await connection.stop().catch(() => undefined);
    }
  }

  private again(run: number): void {
    if (run !== this.run || !this.wanted) return;
    this.liveSignal.set(false);
    this.connection = null;
    clearTimeout(this.retry);
    this.retry = setTimeout(() => run === this.run && void this.open(run), RETRY_MS);
  }

  private async token(): Promise<string> {
    if (this.auth.needsRenewal()) await firstValueFrom(this.auth.refresh()).catch(() => undefined);
    return this.auth.accessToken() ?? '';
  }
}
