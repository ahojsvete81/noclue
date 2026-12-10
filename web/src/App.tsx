import { Link, Route, Routes, useLocation } from 'react-router-dom'
import { ErrorBoundary } from './components/ErrorBoundary'
import { Header } from './components/Header'
import { ArdelinLogo } from './components/ArdelinLogo'
import { Empty } from './components/ui'
import Eval from './pages/Eval'
import Knowledge from './pages/Knowledge'
import ProjectBoard from './pages/ProjectBoard'
import Projects from './pages/Projects'
import SectionWorkspace from './pages/SectionWorkspace'
import Tasks from './pages/Tasks'
import { SimpleApp } from './simple/SimpleApp'

export default function App() {
  const loc = useLocation()
  if (loc.pathname === '/simple' || loc.pathname.startsWith('/simple/')) {
    return (
      <Routes>
        <Route path="/simple/*" element={<SimpleApp />} />
      </Routes>
    )
  }
  return (
    <div className="min-h-screen">
      <Header />
      <main className="mx-auto max-w-[1440px] px-4 pb-16 pt-6 sm:px-6">
        <ErrorBoundary resetKey={loc.pathname}>
        <Routes>
          <Route path="/" element={<Projects />} />
          <Route path="/projects/:id" element={<ProjectBoard />} />
          <Route path="/sections/:id" element={<SectionWorkspace />} />
          <Route path="/tasks" element={<Tasks />} />
          <Route path="/knowledge" element={<Knowledge />} />
          <Route path="/eval" element={<Eval />} />
          <Route
            path="*"
            element={
              <Empty art={<ArdelinLogo className="mb-2 w-56" />} title="Page not found">
                <Link className="text-violet underline" to="/">
                  Back to projects
                </Link>
              </Empty>
            }
          />
        </Routes>
        </ErrorBoundary>
      </main>
    </div>
  )
}
