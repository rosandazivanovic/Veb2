import { createContext, useContext, useState } from 'react';
import { storage } from '../services/storage';

const AuthContext = createContext();

// Čita datum isteka iz JWT-a (bez provjere potpisa, to radi server).
function isTokenExpired(jwt) {
    try {
        const payload = JSON.parse(atob(jwt.split('.')[1].replace(/-/g, '+').replace(/_/g, '/')));
        return typeof payload.exp === 'number' && payload.exp * 1000 <= Date.now();
    } catch {
        return true;
    }
}

function readValidToken() {
    const saved = storage.get('token');
    if (saved && isTokenExpired(saved)) {
        storage.remove('token');
        storage.remove('user');
        return null;
    }
    return saved;
}

export function AuthProvider({ children }) {
    const [token, setToken] = useState(readValidToken);
    const [user, setUser] = useState(() => {
        try {
            const savedUser = readValidToken() ? storage.get('user') : null;
            return savedUser ? JSON.parse(savedUser) : null;
        } catch {
            return null;
        }
    });

    const login = (userData, jwt) => {
        setUser(userData);
        setToken(jwt);
        storage.set('token', jwt);
        storage.set('user', JSON.stringify(userData));
    };

    const logout = () => {
        setUser(null);
        setToken(null);
        storage.remove('token');
        storage.remove('user');
    };

    return (
        <AuthContext.Provider value={{ user, token, login, logout, loading: false }}>
            {children}
        </AuthContext.Provider>
    );
}

// eslint-disable-next-line react-refresh/only-export-components
export const useAuth = () => useContext(AuthContext);