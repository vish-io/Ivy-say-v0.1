namespace IvySay;

// What the pill is doing, as a state rather than as a sentence.
//
// This was nested inside MainWindow until the Garden needed it. It lives on its own so a second
// surface can read the same state without either window owning the vocabulary, and so nothing is
// ever tempted to infer state by parsing the status text: that is how a reworded label silently
// changes an animation.
internal enum PillState { Idle, Listening, Working, Done, Problem }
