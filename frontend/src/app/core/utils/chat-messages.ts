import { ChatMessage } from '../models/chat.models';

/** Adds messages to the ones on screen: each once, oldest first. */
export function mergeMessages(shown: ChatMessage[], arrived: ChatMessage[]): ChatMessage[] {
  const byId = new Map(shown.map((message) => [message.id, message]));
  for (const message of arrived) byId.set(message.id, message);
  return [...byId.values()].sort((a, b) => a.id - b.id);
}

/**
 * The newest page after a break. When so much was missed that it does not reach back to what is on
 * screen, it replaces it, so that no gap goes unnoticed.
 */
export function mergeNewest(
  shown: ChatMessage[],
  hadOlder: boolean,
  newest: ChatMessage[],
  hasOlder: boolean,
): { messages: ChatMessage[]; hasOlder: boolean } {
  const last = shown.at(-1);
  const gap = hasOlder && (!last || newest[0].id > last.id);
  if (!last || gap) return { messages: newest, hasOlder };
  const reachesFurtherBack = newest.length > 0 && newest[0].id < shown[0].id;
  return { messages: mergeMessages(shown, newest), hasOlder: reachesFurtherBack ? hasOlder : hadOlder };
}

/** A random text of 43 letters and digits (32 bytes): a guest's key. */
export function newChatKey(): string {
  const bytes = crypto.getRandomValues(new Uint8Array(32));
  return btoa(String.fromCharCode(...bytes)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

/** The number of one message. */
export function newClientId(): string {
  return newChatKey().slice(0, 22);
}
