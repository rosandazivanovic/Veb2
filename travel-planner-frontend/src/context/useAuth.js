import { createContext, useContext } from 'react';

// Kontekst i hook su odvojeni od AuthProvider komponente, da Vite fast refresh radi ispravno
// (fajl sa komponentom smije izvoziti samo komponente).
export const AuthContext = createContext(null);

export const useAuth = () => useContext(AuthContext);
