import { Component, type ReactNode } from 'react'
import { Card, Empty } from './ui'

/** Keeps a render error in one page from blanking the whole app; resets when `resetKey` changes. */
export class ErrorBoundary extends Component<{ children: ReactNode; resetKey: string }, { error: Error | null; key: string }> {
  state = { error: null as Error | null, key: this.props.resetKey }

  static getDerivedStateFromError(error: Error) {
    return { error }
  }

  static getDerivedStateFromProps(props: { resetKey: string }, state: { error: Error | null; key: string }) {
    return props.resetKey !== state.key ? { error: null, key: props.resetKey } : null
  }

  render() {
    if (this.state.error)
      return (
        <Card>
          <Empty icon="error" title="Something went wrong on this page">
            {this.state.error.message}{' '}
            <button className="cursor-pointer text-violet underline" onClick={() => this.setState({ error: null })}>
              Try again
            </button>
          </Empty>
        </Card>
      )
    return this.props.children
  }
}
