export interface ChatMessage {
  id: number;
  fromStaff: boolean;
  staffName?: string | null;
  text: string;
  /** The browser's own number for the message, so sending it again does not store it twice. */
  clientId: string;
  /** UTC. */
  sentAt: string;
}

/** A message on its way: it has no number of the server yet. */
export interface PendingChatMessage {
  clientId: string;
  text: string;
  failed: boolean;
}

export interface CustomerChat {
  staffOnline: boolean;
  signedIn: boolean;
  started: boolean;
  isClosed: boolean;
  staffReadId: number;
  customerReadId: number;
  messages: ChatMessage[];
  hasOlder: boolean;
}

export interface StartChatRequest {
  name?: string;
  email?: string;
  phone?: string;
  text: string;
}

export interface ChatConversation {
  id: number;
  customerName: string;
  email?: string | null;
  phone?: string | null;
  hasAccount: boolean;
  isClosed: boolean;
  answeredBy?: string | null;
  language: 'en' | 'ar';
  page?: string | null;
  online: boolean;
  lastMessageAt: string;
  lastText?: string | null;
  lastFromStaff: boolean;
  unread: number;
  customerReadId: number;
}

export interface StaffChat {
  conversation: ChatConversation;
  messages: ChatMessage[];
  hasOlder: boolean;
}

export type ChatFilter = 'open' | 'unread' | 'closed';
