import { useEffect, useState } from 'react';
import { EmployeePortal } from './pages/EmployeePortal';
import { TiDashboard } from './pages/TiDashboard';
import { TvDisplay } from './pages/TvDisplay';

export function App() {
  const [pathname, setPathname] = useState(() => window.location.pathname);

  useEffect(() => {
    const onPopState = () => setPathname(window.location.pathname);
    window.addEventListener('popstate', onPopState);
    return () => window.removeEventListener('popstate', onPopState);
  }, []);

  const navigate = (to: string) => {
    if (to === pathname) return;
    window.history.pushState({}, '', to);
    setPathname(to);
  };

  if (pathname.startsWith('/ti')) {
    return <TiDashboard onNavigate={navigate} />;
  }

  if (pathname.startsWith('/tv')) {
    return <TvDisplay onNavigate={navigate} />;
  }

  return <EmployeePortal onNavigate={navigate} />;
}

export default App;
