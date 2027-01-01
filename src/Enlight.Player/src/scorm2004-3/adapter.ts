// SCORM 2004 3rd Edition: the same calls and elements as the 4th, with a saved attempt of 4,000 characters.
import { deliver } from '../delivery/tracking.js';
import { scorm2004 } from '../scorm2004/edition.js';

deliver({ ...scorm2004, limit: 4000 });
