import { useEffect, useRef, useState } from 'react';
import { HubConnectionBuilder } from '@microsoft/signalr';

const MAX_MESSAGE_LENGTH = 500;

export default function RoomChat({ roomCode, playerId }) {
    const [messages, setMessages] = useState([]);
    const [draft, setDraft] = useState('');
    const [connection, setConnection] = useState(null);
    const [isConnected, setIsConnected] = useState(false);
    const [chatError, setChatError] = useState('');
    const messagesEndRef = useRef(null);

    useEffect(() => {
        let isActive = true;
        const hubConnection = new HubConnectionBuilder()
            .withUrl('/gamehub')
            .withAutomaticReconnect()
            .build();

        const joinRoom = async () => {
            try {
                await hubConnection.invoke('JoinRoom', roomCode, playerId);
                if (isActive) {
                    setConnection(hubConnection);
                    setIsConnected(true);
                    setChatError('');
                }
            } catch (error) {
                if (isActive) {
                    setIsConnected(false);
                    setChatError(error?.message || 'Could not join room chat.');
                }
            }
        };

        hubConnection.on('RoomMessage', message => {
            if (isActive) setMessages(current => [...current.slice(-99), message]);
        });
        hubConnection.onreconnecting(() => {
            if (isActive) setIsConnected(false);
        });
        hubConnection.onreconnected(joinRoom);
        hubConnection.onclose(() => {
            if (isActive) setIsConnected(false);
        });

        hubConnection.start()
            .then(joinRoom)
            .catch(error => {
                if (isActive) setChatError(error?.message || 'Could not connect to room chat.');
            });

        return () => {
            isActive = false;
            hubConnection.off('RoomMessage');
            void hubConnection.stop();
        };
    }, [roomCode, playerId]);

    useEffect(() => {
        messagesEndRef.current?.scrollIntoView({ behavior: 'smooth' });
    }, [messages]);

    const sendMessage = async (event) => {
        event.preventDefault();
        const text = draft.trim();
        if (!connection || !text || text.length > MAX_MESSAGE_LENGTH) return;

        try {
            await connection.invoke('SendRoomMessage', roomCode, playerId, text);
            setDraft('');
            setChatError('');
        } catch (error) {
            setChatError(error?.message || 'Could not send message.');
        }
    };

    return (
        <details className="room-chat panel" open>
            <summary className="room-chat__summary">
                <span>Room Chat</span>
                <span className={`room-chat__status ${isConnected ? 'room-chat__status--connected' : ''}`}>
                    {isConnected ? 'Connected' : 'Connecting...'}
                </span>
            </summary>
            <div className="room-chat__messages" aria-live="polite" aria-label="Room chat messages">
                {messages.length === 0 && <p className="room-chat__empty">No messages yet. Say hello!</p>}
                {messages.map((message, index) => (
                    <article className="room-chat__message" key={`${message.sentAt}-${index}`}>
                        <div className="room-chat__message-heading">
                            <strong>{message.senderName}</strong>
                            <time dateTime={message.sentAt}>
                                {new Date(message.sentAt).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}
                            </time>
                        </div>
                        <p>{message.text}</p>
                    </article>
                ))}
                <div ref={messagesEndRef} />
            </div>
            {chatError && <p className="room-chat__error" role="alert">{chatError}</p>}
            <form className="room-chat__form" onSubmit={sendMessage}>
                <input
                    type="text"
                    value={draft}
                    maxLength={MAX_MESSAGE_LENGTH}
                    onChange={event => setDraft(event.target.value)}
                    placeholder="Write a message..."
                    aria-label="Chat message"
                />
                <button type="submit" disabled={!isConnected || !draft.trim()}>
                    Send
                </button>
            </form>
        </details>
    );
}
