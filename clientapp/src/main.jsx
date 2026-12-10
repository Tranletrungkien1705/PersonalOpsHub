import React from 'react';
import ReactDOM from 'react-dom/client';
import App from './App';
import { VinaI18nProvider } from './vinacore-ui';
import './styles/app.css';

ReactDOM.createRoot(document.getElementById('root')).render(
  <React.StrictMode>
    <VinaI18nProvider>
      <App />
    </VinaI18nProvider>
  </React.StrictMode>
);
