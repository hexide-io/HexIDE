### Security

- **A save asks before it writes a member outside its project's folder** (#5920). VB6 writes members wherever the project
  file says, so a project from a download naming `..\..\anything` had a save rewrite that file silently. The first save
  that would write such a member now asks, naming the files. A Yes is kept in your profile for that project and those
  files, never beside the project; a No saves the rest, leaves those members unsaved, and says so in the status bar. A link
  inside the project's folder that leads elsewhere counts as outside it. A member that leads outside this computer's own
  drives, such as through a link to another computer's share, is never written, and nothing is asked or contacted to find
  that out (#5998).
